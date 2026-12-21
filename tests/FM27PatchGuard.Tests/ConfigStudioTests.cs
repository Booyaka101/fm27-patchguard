using FM27PatchGuard.Core.Models;
using FM27PatchGuard.Core.Services;
using Xunit;

namespace FM27PatchGuard.Tests;

public sealed class ConfigStudioTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"fm27-pg-studio-{Guid.NewGuid():N}");

    public ConfigStudioTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void ParseSaveAndReset_PreservesCommentsAndSections()
    {
        var cfgPath = Path.Combine(_tempRoot, "sample.cfg");
        File.WriteAllText(cfgPath, """
            ## Settings file was created by plugin Sample Plugin v1.0.0
            ## Plugin GUID: com.example.sample

            [General]

            ## Toggle feature on or off.
            # Setting type: Boolean
            # Default value: true
            Enabled = true

            ## Quality preset.
            # Setting type: String
            # Default value: Medium
            # Acceptable values: Low, Medium, High
            Quality = Medium

            [Camera]

            ## Minimum height.
            # Setting type: Single
            # Default value: 1.4
            MinHeight = 1.4
            """);

        var studio = new BepInExConfigStudioService();
        var parsed = studio.ParseFile(cfgPath);

        Assert.Equal("Sample Plugin v1.0.0", parsed.DisplayName);
        Assert.Equal("com.example.sample", parsed.PluginGuid);
        Assert.Equal(3, parsed.Entries.Count);

        var enabled = parsed.Entries[0];
        Assert.Equal(ConfigValueKind.Boolean, enabled.Kind);
        Assert.False(enabled.IsModifiedFromDefault);

        var quality = parsed.Entries[1];
        Assert.Equal(ConfigValueKind.Choice, quality.Kind);
        Assert.Equal(["Low", "Medium", "High"], quality.AcceptableValues);

        var minHeight = parsed.Entries[2];
        Assert.Equal(ConfigValueKind.Decimal, minHeight.Kind);

        var saved = studio.SaveChanges(parsed, new Dictionary<(string, string), string>
        {
            [("General", "Enabled")] = "false",
            [("General", "Quality")] = "High",
            [("Camera", "MinHeight")] = "2.2"
        });

        Assert.True(saved.Entries[0].IsModifiedFromDefault);
        Assert.Equal("High", saved.Entries[1].Value);
        Assert.Equal("2.2", saved.Entries[2].Value);

        var raw = File.ReadAllText(cfgPath);
        Assert.Contains("## Toggle feature on or off.", raw);
        Assert.Contains("# Acceptable values: Low, Medium, High", raw);
        Assert.Contains("[Camera]", raw);

        var reset = studio.ResetFileToDefaults(saved);
        Assert.All(reset.Entries, e => Assert.False(e.IsModifiedFromDefault));
        Assert.Equal("true", reset.Entries[0].Value);
        Assert.Equal("Medium", reset.Entries[1].Value);
        Assert.Equal("1.4", reset.Entries[2].Value);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
