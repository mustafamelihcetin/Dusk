using Dusk.Core;

namespace Dusk.Tests;

public class StartupOptionsTests
{
    private static string? NoEnv(string _) => null;

    [Theory]
    [InlineData(new string[0], false, null)]
    [InlineData(new[] { "--deneme" }, true, null)]
    [InlineData(new[] { "--trial" }, true, null)]
    [InlineData(new[] { "--lang", "en" }, false, Lang.En)]
    [InlineData(new[] { "--lang=TR" }, false, Lang.Tr)]
    [InlineData(new[] { "--LANG", "english", "--deneme" }, true, Lang.En)]
    [InlineData(new[] { "--lang", "fr" }, false, null)]
    [InlineData(new[] { "--lang" }, false, null)]
    public void Parses_args(string[] args, bool dry, Lang? lang) =>
        Assert.Equal(new StartupOptions(dry, lang), StartupOptions.Parse(args, NoEnv));

    [Fact]
    public void Environment_is_a_default_args_override_it()
    {
        static string? Env(string k) => k switch { "DUSK_LANG" => "en", "DUSK_TRIAL" => "1", _ => null };
        Assert.Equal(new StartupOptions(true, Lang.En), StartupOptions.Parse([], Env));
        Assert.Equal(Lang.Tr, StartupOptions.Parse(["--lang", "tr"], Env).Language);
    }

    [Fact]
    public void Settings_keep_language_and_drop_invalid_values()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "ayarlar.json");
            new Settings { Language = Lang.En }.Save(path);
            Assert.Equal(Lang.En, Settings.Load(path).Language);
            File.WriteAllText(path, """{ "Language": 9 }""");
            Assert.Null(Settings.Load(path).Language);
        }
        finally { dir.Delete(true); }
    }
}
