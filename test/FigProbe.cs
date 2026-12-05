using System;
using System.Windows.Media;

public static class FigProbe
{
    public static void Main()
    {
        string full = "M 15.22 8.6 C 14.62 5.09 12.54 2.39 10.46 1.13 C 10.1733 0.960067 9.81671 0.960067 9.53 1.13 C 7.59 2.3 5.37 4.89 4.76 8.61 C 1.99 11.26 0.74 13.07 1.19 15.93 C 1.36 17.01 2.33 17.83 3.46 17.83 L 6.64 17.83 C 7.25 18.55 8.17 19 9.15 19 L 10.86 19 C 11.84 19 12.76 18.56 13.37 17.83 L 16.55 17.83 C 17.67 17.83 18.65 17.01 18.82 15.93 C 19.27 13.06 18.02 11.26 15.23 8.6 L 15.22 8.6 Z M 2.97 15.65 C 2.73 14.12 3.12 13 4.63 11.32 C 4.73 13.15 5.18 14.77 5.69 16.03 L 3.46 16.03 C 3.22 16.03 3.01 15.86 2.97 15.65 Z M 9.15 17.2 C 8.58 17.2 8.06 16.88 7.82 16.39 C 7.18 15.08 6.41 13.02 6.41 10.61 C 6.41 6.9 8.25 4.27 10.01 2.98 C 11.82 4.33 13.61 7.14 13.61 10.61 C 13.61 13.02 12.84 15.08 12.2 16.39 C 11.96 16.88 11.43 17.2 10.87 17.2 L 9.15 17.2 Z";

        Console.WriteLine("full string length: " + full.Length);
        try { var g = Geometry.Parse(full); Console.WriteLine("Geometry.Parse OK -> " + g.GetType().Name); }
        catch (Exception ex) { Console.WriteLine("Geometry.Parse FAILED: " + ex.Message); }

        try { var f = PathFigureCollection.Parse(full); Console.WriteLine("PathFigureCollection.Parse OK -> " + f.Count + " figures"); }
        catch (Exception ex) { Console.WriteLine("PathFigureCollection.Parse FAILED: " + ex.Message); }

        // single-figure chunk
        string one = "M 15.22 8.6 C 14.62 5.09 12.54 2.39 10.46 1.13 L 15.22 8.6 Z";
        try { var f = PathFigureCollection.Parse(one); Console.WriteLine("single figure OK -> " + f.Count); }
        catch (Exception ex) { Console.WriteLine("single figure FAILED: " + ex.Message); }

        // three figures but shorter
        string three = "M 0 0 L 1 1 Z M 2 2 L 3 3 Z M 4 4 L 5 5 Z";
        try { var f = PathFigureCollection.Parse(three); Console.WriteLine("three figures OK -> " + f.Count); }
        catch (Exception ex) { Console.WriteLine("three figures FAILED: " + ex.Message); }

        // length test: many figures
        string many = "";
        for (int i = 0; i < 20; i++) many += "M " + i + " " + i + " C " + (i + 1) + " " + i + " " + (i + 2) + " " + i + " " + (i + 3) + " " + i + " Z ";
        try { var f = PathFigureCollection.Parse(many); Console.WriteLine("many figures OK -> " + f.Count + " len " + many.Length); }
        catch (Exception ex) { Console.WriteLine("many figures FAILED: " + ex.Message); }
    }
}