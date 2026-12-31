[CmdletBinding()]
param([Parameter(Mandatory)][string]$Scratch)

# Public packages are preferred. During indexing, reproduce only a reviewed, immutable
# Work Management release. Never fall back to a branch, a nearby version or a sibling tree.
$ErrorActionPreference = 'Stop'
$project = [xml](Get-Content -Raw (Join-Path $PSScriptRoot '../src/CSweet.Agent.SDK/CSweet.Agent.SDK.csproj'))
$id = 'CSweet.WorkManagement.Contracts'
$version = [string]($project.Project.ItemGroup.PackageReference | Where-Object Include -eq $id).Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Expected an exact $id version." }
$lower = $id.ToLowerInvariant()
$url = "https://api.nuget.org/v3-flatcontainer/$lower/$version/$lower.$version.nupkg"
$status = (Invoke-WebRequest -Method Head -Uri $url -SkipHttpErrorCheck -TimeoutSec 30).StatusCode
if ($status -eq 200) { Write-Output 'Published package available.'; return }
if ($status -ne 404) { throw "NuGet availability check failed ($status)." }
$pins = @{ '5.36.0' = 'ab223b2aa3b14dca4f7b93b1dba1a741e4530768'; '5.35.0' = '73617a417cf5acaae4c76c76c7c28ce4699fbfc1'; '5.34.0' = 'ac3d3700ad0f55bd9e5c440dd8307df9654597ca'; '5.33.0' = '29220cc1bf20795164a3fc50e069c962e7f4af6f'; '5.32.0' = '65a05de55966a40314fa61c32405535368cdfed9'; '5.31.0' = 'fa8d7144b53800e52b184aea981a4894d5f09020' }
$commit = $pins[$version]
if (!$commit) { throw "No source pin for $id $version." }
$dir = Join-Path $Scratch ("contracts-" + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $dir 'src'
$feed = Join-Path $dir 'feed'
git init --quiet $source
if ($LASTEXITCODE) { throw 'Could not initialize source checkout.' }
git -C $source remote add origin "https://github.com/CrosswiredStudios/$id.git"
if ($LASTEXITCODE) { throw 'Could not configure the contracts repository.' }
git -C $source fetch --quiet --depth=1 origin $commit
if ($LASTEXITCODE) { throw 'Could not fetch the pinned release.' }
git -C $source checkout --quiet --detach $commit
if ($LASTEXITCODE -or (git -C $source rev-parse HEAD) -cne $commit) { throw 'Wrong source revision.' }
dotnet pack (Join-Path $source "src/$id/$id.csproj") -c Release -o $feed
if ($LASTEXITCODE -or !(Test-Path -LiteralPath (Join-Path $feed "$id.$version.nupkg"))) {
    throw 'Missing or mismatched contract package.'
}
"RestoreAdditionalProjectSources=$feed" | Add-Content -LiteralPath $env:GITHUB_ENV
