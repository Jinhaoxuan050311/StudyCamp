using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

// These property names are also the JSON contract used by the dashboard.
public sealed class State
{
    public int version { get; set; }
    public int revision { get; set; }
    public Course[] courses { get; set; }
    public Assignment[] assignments { get; set; }
}

public sealed class Course
{
    public string id { get; set; }
    public string title { get; set; }
    public string mode { get; set; }
    public string end { get; set; }
    public Stage[] stages { get; set; }
    public CheckItem[] checks { get; set; }
    public Skill[] skills { get; set; }
}

public sealed class Stage
{
    public string title { get; set; }
    public int weight { get; set; }
    public int total { get; set; }
    public int count { get; set; }
}

public sealed class CheckItem
{
    public string title { get; set; }
    public bool done { get; set; }
}

public sealed class Skill
{
    public string title { get; set; }
    public int count { get; set; }
}

public sealed class Assignment
{
    public string title { get; set; }
    public string course { get; set; }
    public string due { get; set; }
    public string method { get; set; }
    public bool done { get; set; }
}

public sealed class ConflictException : Exception
{
    public ConflictException() : base("记录已更新，请刷新后重试。") { }
}

public sealed class Store
{
    public const int MaxBytes = 1024 * 1024;
    const string LocalDate = "yyyy-MM-dd'T'HH:mm";
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    readonly string path;
    readonly string gate;

    public Store(string path)
    {
        this.path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(this.path));
        // Serialize access by the desktop app and CLI on this Windows session.
        using (var hash = SHA256.Create())
            gate = @"Local\StudyCampOpen-" + BitConverter.ToString(
                hash.ComputeHash(Utf8.GetBytes(this.path.ToUpperInvariant())));
        Locked(delegate {
            if (File.Exists(this.path)) return Load();
            if (File.Exists(this.path + ".bak"))
                throw new InvalidDataException("主文件缺失，请先检查并恢复 .bak 备份。");
            var first = Defaults();
            Commit(first, false);
            return first;
        });
    }

    State Locked(Func<State> action)
    {
        using (var mutex = new Mutex(false, gate))
        {
            try
            {
                if (!mutex.WaitOne(5000)) throw new IOException("数据文件正忙，请稍后再试。");
            }
            catch (AbandonedMutexException) { /* We own the lock. Load revalidates the file. */ }
            try { return action(); }
            finally { mutex.ReleaseMutex(); }
        }
    }

    State Load()
    {
        if (new FileInfo(path).Length > MaxBytes)
            throw new InvalidDataException("数据文件超过 1 MiB。");
        try { return Decode(Utf8.GetString(File.ReadAllBytes(path))); }
        catch (DecoderFallbackException e) { throw new InvalidDataException("文件需要使用 UTF-8 编码。", e); }
    }

    public State Read() { return Locked(Load); }

    public State Save(State incoming)
    {
        // Own a snapshot so a stale caller cannot change its revision in place.
        State next = Decode(Encode(incoming));
        return Locked(delegate {
            State old = Load();
            if (next.revision != old.revision) throw new ConflictException();
            if (old.revision == Int32.MaxValue) throw new InvalidDataException("记录版本已到上限。");
            next.revision++;
            Commit(next, true);
            return next;
        });
    }

    void Commit(State state, bool replace)
    {
        byte[] bytes = Utf8.GetBytes(Encode(state));
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (replace) File.Replace(tmp, path, path + ".bak");
            else File.Move(tmp, path);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    static JavaScriptSerializer Json()
    {
        return new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 16 };
    }

    public static string Encode(State state)
    {
        Validate(state);
        try
        {
            string text = Json().Serialize(state);
            Require(Utf8.GetByteCount(text) <= MaxBytes, "记录超过 1 MiB。");
            return text;
        }
        catch (InvalidOperationException e) { throw new InvalidDataException("记录超过 1 MiB。", e); }
        catch (EncoderFallbackException e) { throw new InvalidDataException("记录包含无效字符。", e); }
    }

    public static State Decode(string text)
    {
        Require(!String.IsNullOrWhiteSpace(text), "记录不能为空。");
        try
        {
            Require(Utf8.GetByteCount(text) <= MaxBytes, "记录超过 1 MiB。");
            var json = Json();
            object raw = json.DeserializeObject(text.TrimStart('\uFEFF'));
            CheckShape(raw, typeof(State));
            var state = json.ConvertToType<State>(raw);
            Validate(state);
            return state;
        }
        catch (ArgumentException e) { throw new InvalidDataException("无法解析 JSON 记录。", e); }
        catch (InvalidOperationException e) { throw new InvalidDataException("JSON 记录格式无效。", e); }
        catch (FormatException e) { throw new InvalidDataException("JSON 字段格式无效。", e); }
        catch (OverflowException e) { throw new InvalidDataException("JSON 数值超出范围。", e); }
    }

    // JavaScriptSerializer would silently fill missing fields and coerce strings to numbers.
    static void CheckShape(object value, Type type)
    {
        if (type == typeof(string) || type == typeof(int) || type == typeof(bool))
        {
            Require(value != null && value.GetType() == type, "字段类型不匹配。");
            return;
        }
        if (type.IsArray)
        {
            var items = value as IList;
            Require(items != null && items.Count <= 200, "数组无效或过长。");
            foreach (object item in items) CheckShape(item, type.GetElementType());
            return;
        }
        var obj = value as IDictionary<string, object>;
        PropertyInfo[] props = type.GetProperties();
        Require(obj != null && obj.Count == props.Length, "记录含有多余或缺少的字段。");
        foreach (var prop in props)
        {
            object child;
            Require(obj.TryGetValue(prop.Name, out child), "缺少字段 " + prop.Name);
            CheckShape(child, prop.PropertyType);
        }
    }

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static bool Title(string value)
    {
        return !String.IsNullOrWhiteSpace(value) && value.Length <= 80;
    }

    static bool DateOrEmpty(string value)
    {
        DateTime parsed;
        return value == "" || DateTime.TryParseExact(value, LocalDate, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out parsed);
    }

    static void Validate(State state)
    {
        Require(state != null && state.version == 1 && state.revision >= 0, "记录版本无效。");
        Require(state.courses != null && state.courses.Length >= 1 && state.courses.Length <= 12,
            "请设置 1 至 12 门课程。");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in state.courses)
        {
            Require(c != null && c.id != null && Regex.IsMatch(c.id, @"\A[A-Za-z0-9_-]{1,64}\z")
                && ids.Add(c.id), "课程 ID 无效或重复。");
            Require(Title(c.title) && c.stages != null && c.checks != null && c.skills != null,
                "课程名称或分项无效。");
            if (c.mode == "practice")
            {
                Require(c.end == "" && c.stages.Length == 0 && c.checks.Length == 0 && c.skills.Length == 4,
                    "长期课程需要四个技能，考试信息须留空。");
                foreach (var skill in c.skills)
                    Require(skill != null && Title(skill.title) && skill.count >= 0 && skill.count <= 1000000,
                        "技能名称或练习次数无效。");
                continue;
            }
            Require(c.mode == "exam" && DateOrEmpty(c.end) && c.skills.Length == 0 && c.stages.Length == 3,
                "考试课程需要三个分项和有效的考试结束时间或空字符串。");
            int sum = 0;
            bool finished = true;
            foreach (var s in c.stages)
            {
                Require(s != null && Title(s.title) && s.weight >= 0 && s.weight <= 100 &&
                    s.total >= 1 && s.total <= 9999 && s.count >= 0 && s.count <= s.total,
                    "分项名称、权重或任务数量无效。");
                sum += s.weight;
                finished &= s.count == s.total;
            }
            Require(sum == 100, "三项权重之和须为 100%。");
            Require(c.checks.Length >= 1 && c.checks.Length <= 20, "请设置 1 至 20 个自测项目。");
            foreach (var check in c.checks)
            {
                Require(check != null && Title(check.title), "自测名称无效。");
                Require(!check.done || finished, "完成全部任务后才能确认自测。");
            }
        }
        Require(state.assignments != null && state.assignments.Length <= 200, "最多保存 200 项作业。");
        foreach (var item in state.assignments)
            Require(item != null && Title(item.title) && item.course != null && item.course.Length <= 80
                && item.method != null && item.method.Length <= 2000 && DateOrEmpty(item.due),
                "作业标题、课程、提交说明或截止时间无效。");
    }

    static Course Exam(string id, string title, DateTime end)
    {
        return new Course {
            id = id, title = title, mode = "exam", end = end.ToString(LocalDate, CultureInfo.InvariantCulture),
            stages = new[] {
                new Stage { title = "课件", weight = 30, total = 10 },
                new Stage { title = "习题", weight = 40, total = 8 },
                new Stage { title = "模考", weight = 30, total = 3 }
            },
            checks = new[] {
                new CheckItem { title = "独立完成一道新题" },
                new CheckItem { title = "讲清解题依据" },
                new CheckItem { title = "重做错题并核对" }
            },
            skills = new Skill[0]
        };
    }

    public static State Defaults()
    {
        DateTime today = DateTime.Today;
        return new State {
            version = 1, revision = 0,
            courses = new[] {
                Exam("math", "示例·数学", today.AddDays(14).AddHours(16)),
                Exam("physics", "示例·物理", today.AddDays(25).AddHours(12)),
                new Course {
                    id = "language", title = "示例·外语", mode = "practice", end = "",
                    stages = new Stage[0], checks = new CheckItem[0],
                    skills = new[] {
                        new Skill { title = "听力" }, new Skill { title = "口语" },
                        new Skill { title = "阅读" }, new Skill { title = "写作" }
                    }
                }
            },
            assignments = new[] {
                new Assignment {
                    title = "示例·第 1 章练习", course = "示例·数学",
                    due = today.AddDays(7).AddHours(18).ToString(LocalDate, CultureInfo.InvariantCulture),
                    method = "示例任务，按自己的课程要求修改或删除。", done = false
                }
            }
        };
    }
}
