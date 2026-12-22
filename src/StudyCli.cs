using System;
using System.IO;
using System.Linq;
using System.Text;

// The helper only changes one counter at a time. It cannot replace a plan or clear self-tests.
internal static class StudyCli
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args[0] == "--help")
        {
            Console.WriteLine("StudyCli read | StudyCli add COURSE_ID SLOT REVISION");
            Console.WriteLine("SLOT starts at 1. Read state before and after each change.");
            return 0;
        }
        try
        {
            var store = new Store(AppData.FileName);
            var current = store.Read();
            if (args.Length == 1 && args[0] == "read")
            {
                Console.WriteLine(Store.Encode(current));
                return 0;
            }

            int revision, slot;
            if (args.Length != 4 || args[0] != "add" || !Int32.TryParse(args[2], out slot)
                || !Int32.TryParse(args[3], out revision) || slot < 1)
                throw new ArgumentException("Usage: StudyCli add COURSE_ID SLOT REVISION");
            if (revision != current.revision)
            {
                Console.Error.WriteLine("Revision changed. Read again before updating.");
                return 3;
            }
            Course c = current.courses.SingleOrDefault(x => x.id == args[1]);
            if (c == null) throw new ArgumentException("Unknown course id.");
            if (c.mode == "exam")
            {
                if (slot > c.stages.Length) throw new ArgumentException("Use a stage from 1 to 3.");
                Stage stage = c.stages[slot - 1];
                if (stage.count >= stage.total) throw new InvalidOperationException("Stage already complete.");
                stage.count++;
            }
            else
            {
                if (slot > c.skills.Length) throw new ArgumentException("Use a skill from 1 to 4.");
                c.skills[slot - 1].count++;
            }
            Console.WriteLine(Store.Encode(store.Save(current)));
            return 0;
        }
        catch (ConflictException)
        {
            Console.Error.WriteLine("Revision changed. Read again before updating.");
            return 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }
}
