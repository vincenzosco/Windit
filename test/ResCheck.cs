// Every {StaticResource key} used in the app XAML must be defined in some
// XAML resource dictionary of the app, or the phone parser throws at startup.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class ResCheck
{
    public static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : "Windit";
        var defined = new Dictionary<string, string>();
        var used = new List<KeyValuePair<string, string>>();
        var phoneKeys = new HashSet<string> { "PhoneAccentBrush", "PhoneAccentColor", "PhoneForegroundBrush",
            "PhoneBackgroundBrush", "PhoneChromeBrush", "PhoneTextSmallStyle", "PhoneTextNormalStyle",
            "PhoneTextLargeStyle", "PhoneTextMediumStyle", "PhoneFontSizeSmall", "PhoneFontSizeNormal",
            "PhoneFontSizeLarge", "PhoneMargin", "PhoneHorizontalMargin", "PhoneFontFamilySemiBold" };

        foreach (string path in Directory.GetFiles(root, "*.xaml", SearchOption.AllDirectories))
        {
            if (path.Contains("Bin") || path.Contains("obj")) continue;
            string text = File.ReadAllText(path);
            string name = Path.GetFileName(path);
            foreach (Match m in Regex.Matches(text, "x:Key=\"([^\"]+)\""))
            {
                if (!defined.ContainsKey(m.Groups[1].Value))
                    defined[m.Groups[1].Value] = name;
            }
            foreach (Match m in Regex.Matches(text, "\\{StaticResource ([^}]+)\\}"))
            {
                used.Add(new KeyValuePair<string, string>(m.Groups[1].Value.Trim(), name));
            }
        }

        int missing = 0;
        foreach (var kv in used)
        {
            if (defined.ContainsKey(kv.Key) || phoneKeys.Contains(kv.Key)) continue;
            missing++;
            Console.WriteLine("MISSING RESOURCE '" + kv.Key + "' used in " + kv.Value);
        }
        Console.WriteLine("keys defined: " + defined.Count + ", usages: " + used.Count + ", missing: " + missing);
        return missing == 0 ? 0 : 1;
    }
}