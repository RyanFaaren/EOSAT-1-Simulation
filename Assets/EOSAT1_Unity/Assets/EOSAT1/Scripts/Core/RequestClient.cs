// EOSAT-1 VR - asking mission control for a deployment: smo-vr/1 channel 3, "command requests"
// (C2O sim/docs/VR_INTERFACE_ICD.md section 7a).
//
// Nothing is sent to the spacecraft by this channel. Each request becomes a proposal on the MCS
// (log drawer -> VR requests tab); the flight director sends it as a real command (with the usual
// arming and history) or declines it, and this connection is told which:
//   PENDING -> SENT (tc_seq) | DECLINED (note) | EXPIRED (nobody decided in 15 min)
// Whether the antenna or panel then actually moves is shown by the normal state stream.
//
// The server is the MCS: TCP 8104 next to the simulator's 8100 (one JSON object per line), or
// WebSocket 8105 (laptop) / .../vr/requests (the course's cloud). RequestClient runs the link on a
// background thread; RequestBook keeps track of the requests and is fed on the main thread.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;

namespace Eosat1.Core
{
    public sealed class RequestEntry
    {
        public string Request = "";
        public string Id = "";
        /// <summary>ASKING (sent, no answer yet), PENDING, SENT, DECLINED, EXPIRED, REJECTED, WITHDRAWN.</summary>
        public string State = "";
        public string Note = "";
        public long TcSeq = -1;
        public double ChangedAt;
    }

    /// <summary>The requests this headset has made and what became of them. Main thread only.</summary>
    public sealed class RequestBook
    {
        public static readonly string[] Names = { "deploy_antenna", "deploy_wing_py", "deploy_wing_my", "deploy_both_wings" };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        readonly Dictionary<string, RequestEntry> byRequest = new Dictionary<string, RequestEntry>();
        readonly Dictionary<string, string> idToRequest = new Dictionary<string, string>();

        public bool HelloSeen { get; private set; }

        public static string Plain(string request)
        {
            switch (request)
            {
                case "deploy_antenna": return "antenna";
                case "deploy_wing_py": return "solar panel 2 (+Y)";
                case "deploy_wing_my": return "solar panel 1 (-Y)";
                case "deploy_both_wings": return "both solar panels";
                default: return request ?? "?";
            }
        }

        public RequestEntry Get(string request)
        {
            RequestEntry e;
            return byRequest.TryGetValue(request ?? "", out e) ? e : null;
        }

        /// <summary>True while the flight director still has this one to decide.</summary>
        public bool Open(string request)
        {
            RequestEntry e = Get(request);
            return e != null && (e.State == "ASKING" || e.State == "PENDING");
        }

        /// <summary>The line to send for a new request (and notes it as ASKING).</summary>
        public string Ask(string request, string team, string text, double now)
        {
            RequestEntry e = Get(request) ?? new RequestEntry { Request = request };
            e.State = "ASKING";
            e.Note = "";
            e.TcSeq = -1;
            e.ChangedAt = now;
            byRequest[request] = e;
            var sb = new StringBuilder(160);
            sb.Append("{\"type\":\"request\",\"request\":\"").Append(Esc(request)).Append("\",\"team\":\"").Append(Esc(Cut(team, 32)))
              .Append("\",\"text\":\"").Append(Esc(Cut(text, 200))).Append("\"}");
            return sb.ToString();
        }

        public static string ListLine() { return "{\"type\":\"list\"}"; }

        public string WithdrawLine(string request)
        {
            RequestEntry e = Get(request);
            if (e == null || e.Id.Length == 0) return null;
            return "{\"type\":\"withdraw\",\"id\":\"" + Esc(e.Id) + "\"}";
        }

        /// <summary>A line from the server. Returns a sentence for the person, or null if there's nothing to say.</summary>
        public string Handle(string line, double now)
        {
            object v;
            string err;
            if (!MiniJson.TryParse(line, out v, out err)) return null;
            var d = v as Dictionary<string, object>;
            if (d == null) return null;
            string type;
            MiniJson.TryString(d, "type", out type);
            switch (type)
            {
                case "hello":
                    HelloSeen = true;
                    return null;
                case "request_ack":
                {
                    RequestEntry e = Apply(d, now);
                    if (e == null) return null;
                    bool dup;
                    MiniJson.TryBool(d, "duplicate", out dup);
                    return dup ? "Mission control already has your " + Plain(e.Request) + " request (waiting for the flight director)"
                               : "Asked mission control to deploy the " + Plain(e.Request) + ": waiting for the flight director";
                }
                case "request_update":
                {
                    RequestEntry e = Apply(d, now);
                    if (e == null) return null;
                    switch (e.State)
                    {
                        case "SENT":
                            return "Flight director SENT the " + Plain(e.Request) + " command" + (e.TcSeq >= 0 ? " (#" + e.TcSeq.ToString(Inv) + ")" : "")
                                   + ": watch it deploy";
                        case "DECLINED":
                            return "Flight director DECLINED the " + Plain(e.Request) + " request" + (e.Note.Length > 0 ? ": " + e.Note : "");
                        case "EXPIRED":
                            return "Your " + Plain(e.Request) + " request expired (nobody decided within 15 minutes)";
                        case "WITHDRAWN":
                            return "Your " + Plain(e.Request) + " request was withdrawn";
                        default:
                            return null;
                    }
                }
                case "request_rejected":
                {
                    string reason, request;
                    MiniJson.TryString(d, "reason", out reason);
                    if (!MiniJson.TryString(d, "request", out request))
                    {
                        string id;
                        if (MiniJson.TryString(d, "id", out id)) idToRequest.TryGetValue(id, out request);
                    }
                    RequestEntry e = request != null ? Get(request) : null;
                    if (e == null)
                    {
                        // not tied to one request (e.g. too fast): the newest one still waiting for an answer
                        foreach (RequestEntry x in byRequest.Values)
                            if (x.State == "ASKING" && (e == null || x.ChangedAt > e.ChangedAt)) e = x;
                    }
                    if (e != null)
                    {
                        e.State = "REJECTED";
                        e.Note = reason ?? "";
                        e.ChangedAt = now;
                    }
                    return "Mission control refused the request" + (e != null ? " for the " + Plain(e.Request) : "") + (string.IsNullOrEmpty(reason) ? "" : ": " + reason);
                }
                case "request_list":
                {
                    object list;
                    if (d.TryGetValue("requests", out list) && list is List<object>)
                        foreach (object o in (List<object>)list)
                        {
                            var r = o as Dictionary<string, object>;
                            if (r != null) Apply(r, now);
                        }
                    return null;
                }
                default:
                    return null;
            }
        }

        RequestEntry Apply(Dictionary<string, object> d, double now)
        {
            string id, request, state, note;
            MiniJson.TryString(d, "id", out id);
            if (!MiniJson.TryString(d, "request", out request) && id != null) idToRequest.TryGetValue(id, out request);
            if (string.IsNullOrEmpty(request)) return null;
            RequestEntry e = Get(request) ?? new RequestEntry { Request = request };
            byRequest[request] = e;
            if (!string.IsNullOrEmpty(id))
            {
                e.Id = id;
                idToRequest[id] = request;
            }
            if (MiniJson.TryString(d, "state", out state) && state.Length > 0) e.State = state.ToUpperInvariant();
            e.Note = MiniJson.TryString(d, "note", out note) ? note : "";
            double seq;
            if (MiniJson.TryNumber(d, "tc_seq", out seq)) e.TcSeq = (long)seq;
            e.ChangedAt = now;
            return e;
        }

        static string Cut(string s, int n) { s = s ?? ""; return s.Length > n ? s.Substring(0, n) : s; }

        static string Esc(string s)
        {
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }

    /// <summary>The link to the MCS's request desk, on a background thread. Reconnects by itself.</summary>
    public sealed class RequestClient : IDisposable
    {
        /// <summary>The simulator's state address (host and port, or a ws:// / wss:// address): the desk is found from it.</summary>
        public string Host = "127.0.0.1";
        public int Port = 8100;
        public double ReconnectDelayS = 3.0;
        public double ConnectTimeoutS = 3.0;

        readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
        readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        Thread thread;
        volatile bool stop, connected;
        volatile string endpoint = "";
        volatile Socket socket;
        volatile ClientWebSocket webSocket;
        int connects;

        public bool Connected { get { return connected; } }
        public string Endpoint { get { return endpoint; } }
        /// <summary>Goes up by one on every new connection (to ask for the list again).</summary>
        public int Connects { get { return Interlocked.CompareExchange(ref connects, 0, 0); } }

        /// <summary>The desk's TCP port for the simulator's state port (8100 -> 8104).</summary>
        public static int RequestPort(int statePort) { return statePort + 4; }

        /// <summary>The desk's WebSocket address for the state stream's, or null when there's no sensible guess.</summary>
        public static string RequestUrl(string url)
        {
            Uri u;
            if (!TcpFeedClient.IsWebSocketAddress(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return null;
            var b = new UriBuilder(u);
            string path = u.AbsolutePath.TrimEnd('/');
            if (path.EndsWith("/requests", StringComparison.OrdinalIgnoreCase)) return url;
            if (path.EndsWith("/power", StringComparison.OrdinalIgnoreCase)) path = path.Substring(0, path.Length - 6);
            if (!u.IsDefaultPort && (u.Port == 8101 || u.Port == 8103))
            {
                b.Port = 8105;                                     // the laptop: the MCS's desk, path /vr/requests or /
                b.Path = path.Length > 0 ? path + "/requests" : "/vr/requests";
            }
            else if (path.EndsWith("/vr", StringComparison.OrdinalIgnoreCase)) b.Path = path + "/requests";   // the cloud
            else return null;
            return b.Uri.ToString();
        }

        public void Start()
        {
            if (thread != null) return;
            stop = false;
            thread = new Thread(Run) { IsBackground = true, Name = "EOSAT1 request desk" };
            thread.Start();
        }

        public void Stop()
        {
            stop = true;
            Socket s = socket;
            if (s != null) { try { s.Close(); } catch (Exception) { } }
            ClientWebSocket w = webSocket;
            if (w != null) { try { w.Abort(); } catch (Exception) { } }
            if (thread != null && !thread.Join(1500)) { }
            thread = null;
        }

        public void Dispose() { Stop(); }

        public void Send(string line)
        {
            if (!string.IsNullOrEmpty(line)) outbox.Enqueue(line.TrimEnd('\n'));
        }

        public bool TryReceive(out string line) { return inbox.TryDequeue(out line); }

        void Run()
        {
            if (TcpFeedClient.IsWebSocketAddress(Host)) RunWebSocket();
            else RunTcp();
        }

        void RunTcp()
        {
            var buffer = new byte[8192];
            var line = new List<byte>(1024);
            int port = RequestPort(Port);
            while (!stop)
            {
                Socket s = null;
                endpoint = TcpFeedClient.Describe(Host, port);
                try
                {
                    IPAddress addr = Resolve(Host);
                    s = new Socket(addr.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    socket = s;
                    IAsyncResult ar = s.BeginConnect(new IPEndPoint(addr, port), null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(ConnectTimeoutS))) throw new SocketException((int)SocketError.TimedOut);
                    s.EndConnect(ar);
                    s.NoDelay = true;
                    connected = true;
                    Interlocked.Increment(ref connects);
                    line.Clear();
                    while (!stop)
                    {
                        string o;
                        while (outbox.TryDequeue(out o))
                        {
                            byte[] data = Encoding.UTF8.GetBytes(o + "\n");
                            s.Send(data);
                        }
                        if (s.Poll(100000, SelectMode.SelectRead))
                        {
                            int n = s.Receive(buffer);
                            if (n <= 0) break;
                            for (int k = 0; k < n; k++)
                            {
                                if (buffer[k] == (byte)'\n')
                                {
                                    if (line.Count > 0) inbox.Enqueue(Encoding.UTF8.GetString(line.ToArray()).Trim());
                                    line.Clear();
                                }
                                else if (line.Count < 65536) line.Add(buffer[k]);
                            }
                        }
                    }
                }
                catch (Exception) { }
                finally
                {
                    connected = false;
                    socket = null;
                    if (s != null) { try { s.Close(); } catch (Exception) { } }
                }
                Wait();
            }
        }

        void RunWebSocket()
        {
            var buffer = new byte[8192];
            var msg = new List<byte>(1024);
            while (!stop)
            {
                string url = RequestUrl(Host);
                if (url == null)
                {
                    endpoint = "(no request desk for " + Host + ")";
                    Wait();
                    continue;
                }
                endpoint = url;
                ClientWebSocket ws = null;
                try
                {
                    ws = new ClientWebSocket();
                    ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                    webSocket = ws;
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(ConnectTimeoutS, 10.0))))
                        ws.ConnectAsync(new Uri(url), cts.Token).GetAwaiter().GetResult();
                    connected = true;
                    Interlocked.Increment(ref connects);
                    System.Threading.Tasks.Task<WebSocketReceiveResult> pending = null;
                    while (!stop && ws.State == WebSocketState.Open)
                    {
                        string o;
                        while (outbox.TryDequeue(out o))
                        {
                            byte[] data = Encoding.UTF8.GetBytes(o);
                            ws.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Text, true, CancellationToken.None).Wait(TimeSpan.FromSeconds(3));
                        }
                        if (pending == null) pending = ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                        if (!pending.Wait(100)) continue;
                        WebSocketReceiveResult r = pending.Result;
                        pending = null;
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        for (int k = 0; k < r.Count && msg.Count < 65536; k++) msg.Add(buffer[k]);
                        if (r.EndOfMessage)
                        {
                            foreach (string part in Encoding.UTF8.GetString(msg.ToArray()).Split('\n'))
                                if (part.Trim().Length > 0) inbox.Enqueue(part.Trim());
                            msg.Clear();
                        }
                    }
                }
                catch (Exception) { }
                finally
                {
                    connected = false;
                    webSocket = null;
                    if (ws != null) { try { ws.Abort(); ws.Dispose(); } catch (Exception) { } }
                }
                Wait();
            }
        }

        void Wait()
        {
            double until = MonoClock.Now + ReconnectDelayS;
            while (!stop && MonoClock.Now < until) Thread.Sleep(50);
        }

        static IPAddress Resolve(string host)
        {
            IPAddress a;
            if (IPAddress.TryParse(host, out a)) return a;
            foreach (IPAddress x in Dns.GetHostAddresses(host))
                if (x.AddressFamily == AddressFamily.InterNetwork) return x;
            return Dns.GetHostAddresses(host)[0];
        }
    }
}
