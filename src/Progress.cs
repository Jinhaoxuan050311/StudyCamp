using System;
using System.Globalization;
using System.IO;
using System.Linq;

internal static class AppData
{
    public static string Folder
    {
        get
        {
            string overrideDir = Environment.GetEnvironmentVariable("STUDYCAMP_DATA");
            if (!String.IsNullOrWhiteSpace(overrideDir))
                return Path.GetFullPath(overrideDir);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                "StudyCampOpen");
        }
    }

    public static string FileName { get { return Path.Combine(Folder, "state.json"); } }
}

// Keep the course rules independent of the drawing code and device clock.
internal sealed class Progress
{
    public int Level, XP;
    public double Percent;
    public bool Finished, Ready;
    public int InLevel { get { return XP % 50; } }

    public Progress(Course c)
    {
        if (c.mode == "practice")
        {
            XP = 10 * c.skills.Sum(s => s.count);
            Level = 1 + XP / 50;
            Percent = 2 * InLevel;
            return;
        }

        double total = c.stages.Sum(s => (double)s.weight * s.count / s.total);
        Finished = c.stages.All(s => s.total == s.count);
        Ready = Finished && c.checks.All(s => s.done);
        Level = Ready ? 10 : Math.Min(9, (int)Math.Floor(total / 10 + 1e-9));
        Percent = OneDecimal(total);
    }

    public static double OneDecimal(double value)
    {
        return Math.Round(value, 1, MidpointRounding.AwayFromZero);
    }

    public static int Days(Course course, DateTime localNow)
    {
        if (course.mode != "exam" || String.IsNullOrEmpty(course.end)) return -1;
        DateTime end = DateTime.ParseExact(course.end, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        return localNow >= end ? -1 : (end.Date - localNow.Date).Days;
    }
}
