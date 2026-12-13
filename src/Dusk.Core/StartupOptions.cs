namespace Dusk.Core;

/// <summary>
/// Command-line switches:
///   --lang en | --lang tr   (or --lang=en)  pick the interface language
///   --trial | --deneme                     trial mode: log instead of acting
/// Environment variables DUSK_LANG and DUSK_DENEME / DUSK_TRIAL do the same.
/// </summary>
public sealed record StartupOptions(bool DryRun, Lang? Language)
{
    public static StartupOptions Parse(IReadOnlyList<string> args, Func<string, string?> env)
    {
        bool dry = env("DUSK_DENEME") == "1" || env("DUSK_TRIAL") == "1";
        Lang? lang = ParseLang(env("DUSK_LANG"));

        for (int i = 0; i < args.Count; i++)
        {
            var a = args[i].Trim();
            if (a.Equals("--deneme", StringComparison.OrdinalIgnoreCase) || a.Equals("--trial", StringComparison.OrdinalIgnoreCase))
                dry = true;
            else if (a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase))
                lang = ParseLang(a["--lang=".Length..]) ?? lang;
            else if (a.Equals("--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
                lang = ParseLang(args[++i]) ?? lang;
        }
        return new StartupOptions(dry, lang);
    }

    private static Lang? ParseLang(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "en" or "english" => Lang.En,
        "tr" or "turkish" or "türkçe" => Lang.Tr,
        _ => null,
    };
}
