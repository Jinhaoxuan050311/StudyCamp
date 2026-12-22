using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal static class StoreTests
{
    static void Assert(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
    }

    static void Invalid(Action run)
    {
        try { run(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Expected InvalidDataException");
    }

    static void ValidateExamples()
    {
        var state = Store.Defaults();
        string text = Store.Encode(state);
        Assert(Store.Encode(Store.Decode(text)) == text, "JSON round trip");
        Invalid(() => Store.Decode("{"));
        Invalid(() => Store.Decode("null"));
        Invalid(() => Store.Decode(text.Replace("\"revision\":0,", "")));
        Invalid(() => Store.Decode(text.Replace("\"count\":0", "\"count\":1.5")));
        Invalid(() => Store.Decode(text.Replace("\"done\":false", "\"done\":\"false\"")));
        Invalid(() => Store.Decode(text.Replace("\"version\":1", "\"version\":2")));
        Invalid(() => Store.Decode(new string('A', Store.MaxBytes + 1)));
        var exam = state.courses[0];
        exam.stages[0].weight++;
        Invalid(() => Store.Encode(state));
        exam.stages[0].weight--;
        exam.stages[0].total = 0;
        Invalid(() => Store.Encode(state));
        exam.stages[0].total = 10;
        exam.checks[0].done = true;
        Invalid(() => Store.Encode(state));
        foreach (var stage in exam.stages) stage.count = stage.total;
        Store.Decode(Store.Encode(state));
        exam.end = "2031-02-29T25:99";
        Invalid(() => Store.Encode(state));
        exam.end = "";
        state.courses[2].skills[0].count = 1000001;
        Invalid(() => Store.Encode(state));
        state.courses[2].skills[0].count = 0;
        state.courses[1].id = exam.id.ToUpperInvariant();
        Invalid(() => Store.Encode(state));
    }

    static void CheckFiles(string file)
    {
        var a = new Store(file);
        var b = new Store(file);
        string start = File.ReadAllText(file);
        State first = a.Read();
        Assert(first.revision == 0 && first.courses.Length == 3, "initial template");
        first.courses[0].stages[0].count++;
        Assert(a.Save(first).revision == 1 && first.revision == 0, "revision update");
        Assert(File.ReadAllText(file + ".bak") == start, "first backup");
        int wins = 0, conflicts = 0;
        var fromA = a.Read();
        var fromB = b.Read();
        string previous = File.ReadAllText(file);
        Parallel.Invoke(
            () => Attempt(a, fromA, ref wins, ref conflicts),
            () => Attempt(b, fromB, ref wins, ref conflicts));
        Assert(wins == 1 && conflicts == 1 && a.Read().revision == 2, "concurrent save");
        Assert(File.ReadAllText(file + ".bak") == previous, "backup rotation");
        var latest = a.Read();
        File.WriteAllText(file, "{");
        Invalid(() => a.Read());
        Invalid(() => b.Save(latest));
        Invalid(() => new Store(file));
        Assert(File.ReadAllText(file) == "{", "preserve invalid file");
        File.Delete(file);
        Invalid(() => new Store(file));
        File.Copy(file + ".bak", file);
        Assert(new Store(file).Read().revision == 1, "manual recovery");
    }

    static void Attempt(Store store, State state, ref int wins, ref int conflicts)
    {
        try { store.Save(state); Interlocked.Increment(ref wins); }
        catch (ConflictException) { Interlocked.Increment(ref conflicts); }
    }

    public static int Main(string[] args)
    {
        string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            ValidateExamples();
            CheckFiles(file);
            Console.WriteLine("PASS JSON, validation, revisions, concurrency, backups and recovery");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".bak");
        }
    }
}
