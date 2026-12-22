using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// One short HTTP/1.1 request per connection. No URL is mapped to a disk path.
internal sealed class LocalDashboard : IDisposable
{
    const int MaxBody = 1024 * 1024;
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    readonly Store store;
    readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
    readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
    readonly string host, key;
    volatile bool closed;

    // A fragment stays in the browser. Only the dashboard script sends the key.
    public string Url { get { return "http://" + host + "/#" + key; } }

    public LocalDashboard(Store store)
    {
        if (store == null) throw new ArgumentNullException("store");
        this.store = store;
        byte[] secret = new byte[32];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(secret);
        key = BitConverter.ToString(secret).Replace("-", "");
        listener.ExclusiveAddressUse = true;
        listener.Start(16);
        host = listener.LocalEndpoint.ToString();
        new Thread(Accept) { IsBackground = true, Name = "StudyCamp dashboard" }.Start();
    }

    void Accept()
    {
        while (!closed)
        {
            try
            {
                var client = listener.AcceptTcpClient();
                lock (clients)
                {
                    if (closed || clients.Count >= 16) { client.Close(); continue; }
                    clients.Add(client);
                }
                ThreadPool.QueueUserWorkItem(Serve, client);
            }
            catch (SocketException) { if (!closed) Thread.Sleep(100); }
            catch (InvalidOperationException) { return; } // Listener was stopped.
        }
    }

    public void Dispose()
    {
        lock (clients)
        {
            if (closed) return;
            closed = true;
            listener.Stop();
            foreach (var client in clients) client.Close();
        }
    }

    void Serve(object item)
    {
        var client = (TcpClient)item;
        try
        {
            // The overall deadline also covers clients sending a byte at a time.
            using (var deadline = new Timer(_ => client.Close(), null, 15000, Timeout.Infinite))
            using (var stream = client.GetStream())
            {
                client.ReceiveTimeout = client.SendTimeout = 5000;
                Reply reply;
                try { reply = Route(new BufferedStream(stream)); }
                catch (ConflictException) { reply = Error("409 Conflict", "进度已经更新，请刷新后重试。"); }
                catch (InvalidDataException) { reply = Error("400 Bad Request", "请检查请求格式和学习数据。"); }
                catch (DecoderFallbackException) { reply = Error("400 Bad Request", "请使用 UTF-8 编码。"); }
                catch (Exception) { reply = Error("500 Internal Server Error", "无法读写进度，请检查本地数据文件。"); }
                reply.WriteTo(stream);
            }
        }
        catch (IOException) { } // Browser disconnected or timed out.
        catch (SocketException) { }
        catch (InvalidOperationException) { } // Closed during shutdown.
        finally
        {
            lock (clients) clients.Remove(client);
            client.Close();
        }
    }

    static string ReadLine(Stream input, ref int budget)
    {
        var line = new StringBuilder();
        while (--budget > 0)
        {
            int c = input.ReadByte();
            if (c == '\r' && input.ReadByte() == '\n') { budget--; return line.ToString(); }
            if (c < 32 || c > 126) throw new InvalidDataException();
            line.Append((char)c);
        }
        throw new InvalidDataException();
    }

    Reply Route(Stream input)
    {
        int budget = 16384;
        string[] request = ReadLine(input, ref budget).Split(' ');
        if (request.Length != 3 || request[2] != "HTTP/1.1") throw new InvalidDataException();
        string method = request[0], path = request[1];
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string line;
        while ((line = ReadLine(input, ref budget)).Length > 0)
        {
            int colon = line.IndexOf(':');
            if (colon <= 0) throw new InvalidDataException();
            string name = line.Substring(0, colon);
            if (name.Contains(" ") || headers.ContainsKey(name)) throw new InvalidDataException();
            headers.Add(name, line.Substring(colon + 1).Trim());
        }

        string value;
        if (!headers.TryGetValue("Host", out value) || value != host ||
            ((headers.TryGetValue("Origin", out value) || method == "POST") && value != "http://" + host))
            return Error("403 Forbidden", "请求来源不匹配。");
        if (headers.ContainsKey("Transfer-Encoding") || headers.ContainsKey("Content-Encoding") ||
            headers.ContainsKey("Upgrade") || headers.ContainsKey("Expect")) throw new InvalidDataException();

        int size = 0;
        if (headers.TryGetValue("Content-Length", out value) &&
            !Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out size))
            throw new InvalidDataException();
        if (size > MaxBody) return Error("413 Payload Too Large", "数据不能超过 1 MiB。");
        if (method == "GET" && size != 0) throw new InvalidDataException();

        if (method == "GET")
        {
            if (path == "/") return Asset("index.html", "text/html");
            if (path == "/app.js") return Asset("app.js", "text/javascript");
            if (path == "/style.css") return Asset("style.css", "text/css");
        }
        if (path != "/api/state") return Error("404 Not Found", "找不到此页面。");
        if (!headers.TryGetValue("X-Study-Key", out value) || value != key)
            return Error("403 Forbidden", "请从桌面便签重新打开看板。");
        if (method == "GET") return Json(store.Read());
        if (method != "POST") return Error("405 Method Not Allowed", "仅支持读取和保存。");
        if (!headers.TryGetValue("Content-Type", out value) ||
            !String.Equals(value.Split(';')[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase))
            return Error("415 Unsupported Media Type", "需要 JSON 数据。");
        if (size == 0) throw new InvalidDataException();

        byte[] body = new byte[size];
        for (int pos = 0; pos < size; )
        {
            int count = input.Read(body, pos, size - pos);
            if (count == 0) throw new InvalidDataException();
            pos += count;
        }
        return Json(store.Save(Store.Decode(Utf8.GetString(body))));
    }

    static Reply Asset(string name, string type)
    {
        using (var source = typeof(LocalDashboard).Assembly.GetManifestResourceStream("StudyCamp." + name))
        using (var buffer = new MemoryStream())
        {
            if (source == null) return Error("500 Internal Server Error", "程序缺少内嵌网页资源。");
            source.CopyTo(buffer);
            return new Reply("200 OK", type, buffer.ToArray());
        }
    }

    static Reply Json(State value)
    {
        return new Reply("200 OK", "application/json", Utf8.GetBytes(Store.Encode(value)));
    }

    // Messages are constants. Do not include request details or exception text.
    static Reply Error(string status, string message)
    {
        return new Reply(status, "application/json", Utf8.GetBytes("{\"error\":\"" + message + "\"}"));
    }

    sealed class Reply
    {
        readonly string status, type;
        readonly byte[] body;

        public Reply(string status, string type, byte[] body)
        {
            this.status = status;
            this.type = type;
            this.body = body;
        }

        public void WriteTo(Stream stream)
        {
            string head = "HTTP/1.1 " + status + "\r\nContent-Type: " + type + "; charset=utf-8\r\n" +
                "Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                "Connection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\n" +
                "X-Content-Type-Options: nosniff\r\nCross-Origin-Resource-Policy: same-origin\r\n" +
                "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
                "img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(head);
            stream.Write(bytes, 0, bytes.Length);
            stream.Write(body, 0, body.Length);
        }
    }
}
