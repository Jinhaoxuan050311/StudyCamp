using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Windows.Forms;

internal sealed partial class StudyNote
{
    internal void VerifyPages()
    {
        // Ensure the last page can wrap back without an out-of-range row.
        if (Pages != 2 || Rows != 3) throw new Exception("first page");
        NextPage();
        if (Rows != 1 || Row(0).id != "another") throw new Exception("last page");
        NextPage();
        if (Rows != 3 || page != 0) throw new Exception("page wrap");
    }

    internal void RenderExample(string path, int detail)
    {
        selected = detail;
        toHeight = reveal = detail < 0 ? 0 : PanelH;
        using (var b = new Bitmap(2 * W, 2 * NoteHeight))
        using (var g = Graphics.FromImage(b))
        {
            g.ScaleTransform(2, 2);
            DrawNote(g);
            b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
        if (detail >= 0 && Hit(new Point(Px(36), Px(RowY(detail) + Step + 17))) != -1)
            throw new Exception("A detail row matched a course click");
    }
}

internal static class AppTests
{
    static void Assert(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    static string Request(Uri url, string path, int expected, string json = null, bool withKey = true)
    {
        var req = (HttpWebRequest)WebRequest.Create(new Uri(url,path));
        req.Proxy = null;
        req.KeepAlive = false;
        req.Timeout = 4000;
        req.ServicePoint.Expect100Continue = false;
        if (withKey) req.Headers.Add("X-Study-Key", url.Fragment.Substring(1));
        if (json != null)
        {
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Headers.Add("Origin", url.GetLeftPart(UriPartial.Authority));
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            req.ContentLength = bytes.Length;
            using (var writer = req.GetRequestStream()) writer.Write(bytes, 0, bytes.Length);
        }
        HttpWebResponse response;
        try { response = (HttpWebResponse)req.GetResponse(); }
        catch (WebException e)
        {
            if (e.Response == null) throw;
            response = (HttpWebResponse)e.Response;
        }
        using (response)
        using (var reader = new StreamReader(response.GetResponseStream()))
        {
            Assert((int)response.StatusCode == expected, path + " " + response.StatusCode);
            return reader.ReadToEnd();
        }
    }

    [STAThread] static int Main()
    {
        var dir = Path.Combine(Environment.CurrentDirectory, ".build", "test-"+Guid.NewGuid().ToString("N"));
        try
        {
            var example = Store.Defaults();
            var c = example.courses[0];
            var date = new DateTime(2030,4,3);
            c.end = "2030-04-03T16:00";
            Assert(Progress.Days(c,date.AddSeconds(-1))==1, "midnight");
            Assert(Progress.Days(c,date.AddHours(15))==0, "exam day");
            Assert(Progress.Days(c,date.AddHours(16))==-1, "finished exam");
            c.stages[0].count=5;
            Assert(new Progress(c).Percent==15 && new Progress(c).Level==1, "weighted progress");
            foreach(var stage in c.stages) stage.count=stage.total;
            Assert(new Progress(c).Level==9,"mastery gate");
            foreach(var check in c.checks) check.done=true;
            Assert(new Progress(c).Ready && new Progress(c).Level==10, "mastery completed");
            var p=example.courses[2];
            p.skills[0].count=66;
            Assert(new Progress(p).Level==14 && new Progress(p).InLevel==10, "repeating levels");
            var store=new Store(Path.Combine(dir, "state.json"));
            using (var server=new LocalDashboard(store))
            {
                var uri=new Uri(server.Url);
                Assert(Request(uri,"/",200).Contains("/app.js"),"HTML");
                Assert(Request(uri,"/style.css",200).Length>100,"CSS");
                Assert(Request(uri,"/app.js",200).Length>100,"script");
                Request(uri,"/api/state",403,null,false);
                Request(uri,"/state.json",404);
                string original=Request(uri,"/api/state",200);
                var state=Store.Decode(original);
                var math=state.courses[0];
                math.stages[0].count=8;
                math.stages[1].count=4;
                math.stages[2].count=1;
                state.courses[1].stages[0].count=6;
                state.courses[2].skills[1].count=7;
                state.courses[2].skills[2].count=1;
                Assert(Store.Decode(Request(uri,"/api/state",200,Store.Encode(state))).revision==1,"save");
                Request(uri,"/api/state",409,original);
                Request(uri,"/api/state",400,"{}");
                Assert(store.Read().revision==1,"invalid saves changed revision");
            }
            using (var note=new StudyNote(store,true))
            {
                note.RenderExample(".build/note.png",-1);
                note.RenderExample(".build/expanded.png",0);
                note.RenderExample(".build/practice.png",2);
            }
            var fourth = Store.Defaults().courses[0];
            fourth.id = "another";
            var more = store.Read();
            var courses = more.courses;
            Array.Resize(ref courses, 4);
            courses[3] = fourth;
            more.courses = courses;
            store.Save(more);
            using (var note = new StudyNote(store, true)) note.VerifyPages();
            Console.WriteLine("PASS paging, levels, countdown, dashboard, concurrency and native rendering");
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir,true);
        }
    }
}
