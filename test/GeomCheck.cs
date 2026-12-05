// Validates every geometry string in the app XAML with the WPF Geometry parser
// (same grammar as the phone XAML parser). Catches malformed path data that
// would crash the WP app during InitializeComponent.
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;

public static class GeomCheck
{
    public static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : "Windit";
        int total = 0, bad = 0;
        foreach (string path in Directory.GetFiles(root, "*.xaml", SearchOption.AllDirectories))
        {
            if (path.Contains("Bin") || path.Contains("obj")) continue;
            string text = File.ReadAllText(path);
            foreach (Match m in Regex.Matches(text, "Data=\"([^\"]+)\""))
            {
                string data = m.Groups[1].Value;
                if (data.IndexOfAny("MmLlCcQqAaZz".ToCharArray()) < 0) continue;
                total++;
                try { Geometry.Parse(data); }
                catch (Exception ex)
                {
                    bad++;
                    if (bad <= 5) Console.WriteLine("BAD Data= in " + Path.GetFileName(path) + ": " + data.Substring(0, Math.Min(70, data.Length)) + " -> " + ex.Message);
                }
            }
            foreach (Match m in Regex.Matches(text, "<Geometry[^>]*>([^<]+)</Geometry>"))
            {
                string data = m.Groups[1].Value.Trim();
                total++;
                try { Geometry.Parse(data); }
                catch (Exception ex)
                {
                    bad++;
                    if (bad <= 5) Console.WriteLine("BAD <Geometry> in " + Path.GetFileName(path) + ": " + data.Substring(0, Math.Min(70, data.Length)) + " -> " + ex.Message);
                }
            }
            // StaticResource keys referenced vs defined (same file set)
        }
        Console.WriteLine("checked " + total + " geometries, " + bad + " invalid");
        return bad == 0 ? 0 : 1;
    }
}