using Xunit;

namespace CSweet.Agent.SDK.Tests;

public sealed class BrowserRecordInventoryTests
{
    [Fact]
    public void Existing_records_are_discovered_and_historical_and_build_copies_are_excluded()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string record = BrowserScenarios.RecordBegin + "\n" + "\u0060\u0060\u0060json\n" +
                """{"contract":1,"valid":true,"passed":true,"problems":[],"scenarios":[]}""" +
                "\n\u0060\u0060\u0060\n" + BrowserScenarios.RecordEnd;
            void Save(string path, string text) => File.WriteAllText(Path.Combine(root.FullName, path), text);
            root.CreateSubdirectory("dist");
            Save("dist/a.md", record);
            Save("old.md", BrowserScenarios.Historical + "\n" + record);
            Save("wall.md", record);
            Save("life.md", record);
            Assert.Equal(["life.md", "wall.md"], BrowserScenarios.ActiveRecords(root.FullName).Select(x => x.Path));
            Save("wall.md", BrowserScenarios.RecordBegin);
            Assert.Throws<ArgumentException>(() => BrowserScenarios.ActiveRecords(root.FullName));
        }
        finally { root.Delete(true); }
    }
}
