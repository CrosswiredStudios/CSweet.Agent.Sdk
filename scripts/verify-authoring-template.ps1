[CmdletBinding()]
param([string]$DependencyFeed)

$ErrorActionPreference = 'Stop'
$sdkRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$tempBase = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
$tempRoot = Join-Path $tempBase ("csweet-agent-template-" + [Guid]::NewGuid().ToString('N'))
$feed = Join-Path $tempRoot 'feed'
$generated = Join-Path $tempRoot 'VerifiedAgent'
$nugetConfig = Join-Path $tempRoot 'NuGet.config'
$previousCliHome = $env:DOTNET_CLI_HOME

try {
    New-Item -ItemType Directory -Force $feed | Out-Null
    if ($DependencyFeed) {
        Get-ChildItem -LiteralPath $DependencyFeed -Filter '*.nupkg' -File |
            Copy-Item -Destination $feed
    }

    $escapedFeed = [System.Security.SecurityElement]::Escape($feed)
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="authoring-test" value="$escapedFeed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@ | Set-Content -LiteralPath $nugetConfig -Encoding utf8

    $sdkProject = Join-Path $sdkRoot 'src/CSweet.Agent.SDK/CSweet.Agent.SDK.csproj'
    & dotnet restore $sdkProject `
        --configfile $nugetConfig `
        -p:UseLocalCSweetWorkManagementContracts=false
    if ($LASTEXITCODE -ne 0) { throw 'SDK package restore failed.' }

    & dotnet pack $sdkProject `
        --configuration Release `
        --output $feed `
        --no-restore `
        -p:UseLocalCSweetWorkManagementContracts=false `
        -p:CSweetAgentSdkPackageVersion=5.84.0
    if ($LASTEXITCODE -ne 0) { throw 'SDK package creation failed.' }

    $testingProject = Join-Path $sdkRoot 'src/CSweet.Agent.Testing/CSweet.Agent.Testing.csproj'
    & dotnet pack $testingProject --configuration Release --output $feed `
        -p:RestoreConfigFile=$nugetConfig -p:UseLocalCSweetWorkManagementContracts=false
    if ($LASTEXITCODE -ne 0) { throw 'Testing package creation failed.' }

    $env:DOTNET_CLI_HOME = Join-Path $tempRoot 'dotnet-home'
    & dotnet new install (Join-Path $sdkRoot 'templates/CSweet.Agent.Template')
    if ($LASTEXITCODE -ne 0) { throw 'Template installation failed.' }

    & dotnet new csweet-agent `
        --output $generated `
        --name VerifiedAgent `
        --AgentId com.example.verified-agent `
        --DisplayName 'Verified Agent' `
        --AgentPurpose 'Verifies the standalone C-Sweet agent template.' `
        --PublisherId org.publisher `
        --PublisherName 'Example Publisher' `
        --AgentVersion 0.1.0 `
        --PrimaryCapability example.verify.v1 `
        --SdkVersion 5.84.0
    if ($LASTEXITCODE -ne 0) { throw 'Template generation failed.' }

    Copy-Item -LiteralPath $nugetConfig -Destination (Join-Path $generated 'NuGet.config')

    $instructions = Get-Content -Raw -LiteralPath (Join-Path $generated 'AGENTS.md')
    $claude = Get-Content -Raw -LiteralPath (Join-Path $generated 'CLAUDE.md')
    $copilot = Get-Content -Raw -LiteralPath (Join-Path $generated '.github/copilot-instructions.md')
    if (!$instructions.Contains('AgentTestHost') -or !$instructions.Contains('AgentHarness') -or
        $claude.Trim() -ne '@AGENTS.md' -or !$copilot.Contains('../AGENTS.md')) {
        throw 'Generated agent instructions must expose the agent-flow test requirement to coding assistants.'
    }

    $generatedProject = Get-Content `
        -LiteralPath (Join-Path $generated 'src/VerifiedAgent/VerifiedAgent.csproj') `
        -Raw
    if ($generatedProject -notmatch 'PackageReference Include="CSweet.Agent.SDK" Version="5.84.0"') {
        throw 'Generated agent does not use the pinned SDK package.'
    }
    if ($generatedProject -match 'ProjectReference') {
        throw 'Generated agent contains a source-tree project reference.'
    }

    $manifest = Get-Content -LiteralPath (Join-Path $generated 'csweet-plugin.json') -Raw |
        ConvertFrom-Json
    if ($manifest.id -ne 'com.example.verified-agent' -or
        $manifest.publisher.id -ne 'org.publisher' -or
        $manifest.provides[0].name -ne 'example.verify.v1') {
        throw 'Template parameters were not substituted exactly.'
    }

    & dotnet test (Join-Path $generated 'VerifiedAgent.slnx') --configuration Release
    if ($LASTEXITCODE -ne 0) { throw 'Generated repository tests failed.' }

    & dotnet run --project (Join-Path $generated 'src/VerifiedAgent') `
        --configuration Release `
        --no-build `
        -- `
        --self-test
    if ($LASTEXITCODE -ne 0) { throw 'Generated agent self-test failed.' }
}
finally {
    $env:DOTNET_CLI_HOME = $previousCliHome
    $resolvedTemp = [System.IO.Path]::GetFullPath($tempRoot)
    if ($resolvedTemp.StartsWith($tempBase, [StringComparison]::OrdinalIgnoreCase) -and
        (Test-Path -LiteralPath $resolvedTemp)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
