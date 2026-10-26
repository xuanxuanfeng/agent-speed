using System.Text.Json;
using AgentSpeed.Presentation.Settings;

namespace AgentSpeed.Presentation.Tests;

public class CodexExtraRootSettingsTests
{
    [Theory]
    [InlineData("{\"version\":2,\"sources\":{}}")]
    [InlineData("{\"version\":2,\"sources\":{\"codexExtraRoot\":\"relative/sessions\"}}")]
    [InlineData("{\"version\":2,\"sources\":{\"codexExtraRoot\":123}}")]
    public void MissingOrInvalidExtraFolderStaysDisabled(string json)
    {
        var settings = SettingsSerializer.Deserialize(json);
        Assert.Null(settings.CodexExtraRoot);
        Assert.Null(settings.ToMonitorConfiguration().CodexExtraRoot);
    }

    [Fact]
    public void ExtraCodexFolderSurvivesSavingAndChangesMonitorConfiguration()
    {
        var extra = Path.Combine(Path.GetTempPath(), "codex-cli", "sessions");
        var json = JsonSerializer.Serialize(new { version = 2, sources = new { codexExtraRoot = extra } });
        var settings = SettingsSerializer.Deserialize(json);
        using var saved = JsonDocument.Parse(SettingsSerializer.Serialize(settings));
        Assert.True(saved.RootElement.GetProperty("sources").TryGetProperty("codexExtraRoot", out var value));
        Assert.Equal(extra, value.GetString());
        Assert.NotEqual(AppSettings.Default.ToMonitorConfiguration(), settings.ToMonitorConfiguration());
        Assert.Equal(settings.ToMonitorConfiguration(), SettingsSerializer.Deserialize(SettingsSerializer.Serialize(settings)).ToMonitorConfiguration());
    }
}
