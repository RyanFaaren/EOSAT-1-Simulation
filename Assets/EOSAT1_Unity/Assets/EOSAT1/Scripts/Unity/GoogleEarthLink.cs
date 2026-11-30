// EOSAT-1 VR - the satellite camera's view in Google Earth: real imagery of the ground the
// camera looks at, following the simulation live.
//
//   E           live view in Google Earth Pro (the free desktop app): writes a small .kml file
//               and opens it; Earth Pro then flies along with the camera, reloading every second
//               from this app (http://localhost:8765/view.kml). Keep the simulation running.
//   Shift + E   a one-off view of the same spot in Google Earth on the web (no live following).
//
// Works with every data source (Sandbox, Replay, Live link) and with or without the headset.
// The camera's zoom ([ ]) changes how wide the Google Earth view is. Google Earth Pro:
// https://www.google.com/earth/about/versions/ ("Earth Pro on desktop").
// Adds itself to the simulation at runtime, like the speed slider.
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Eosat1.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class GoogleEarthLink : MonoBehaviour
    {
        public EosatApp app;
        public int port = 8765;
        [Tooltip("Seconds between updates of the live view.")]
        public float updateEvery = 0.5f;

        ViewDirector views;
        volatile string viewKml;
        TcpListener listener;
        Thread thread;
        volatile bool stop;
        float nextUpdate;
        EarthViewResult last;

        // ------------------------------------------------------------------ adding itself
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Attach();
        }

        static void Attach()
        {
            EosatApp a = FindAnyObjectByType<EosatApp>();
            if (a == null || a.GetComponent<GoogleEarthLink>() != null) return;
            a.gameObject.AddComponent<GoogleEarthLink>().app = a;
        }

        string ViewUrl { get { return "http://localhost:" + port + "/view.kml"; } }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (app == null) return;
            if (views == null) views = FindAnyObjectByType<ViewDirector>();

            if (Time.unscaledTime >= nextUpdate)
            {
                nextUpdate = Time.unscaledTime + updateEvery;
                Refresh();
            }

            if (HudStyle.ModalActive || InputShim.Ctrl || VrKeyFlight.KeysTaken || !InputShim.Down(KeyCode.E)) return;   // flying with the keys: E goes up
            bool shift = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
            if (shift) OpenWeb();
            else OpenEarthPro();
        }

        void Refresh()
        {
            DisplayState s = app.State;
            if (s == null || !s.Valid)
            {
                last = default(EarthViewResult);
                viewKml = GoogleEarthView.ViewKml(last, null);
                return;
            }
            double fov = views != null ? views.fieldOfViewDeg : 45.0;
            EciConvention conv = app.space != null ? app.space.eciConvention : EciConvention.J2000;
            last = GoogleEarthView.Compute(s.PosEciKm, s.QBodyToEci, s.SimTime, conv, fov);
            viewKml = GoogleEarthView.ViewKml(last, AstroTime.ToIso(s.SimTime));
        }

        // ------------------------------------------------------------------ opening it
        public void OpenEarthPro()
        {
            if (!StartServer()) return;
            Refresh();
            string file;
            try
            {
                string dir = Application.persistentDataPath;
                Directory.CreateDirectory(dir);
                file = Path.Combine(dir, "EOSAT-1 live camera view.kml");
                File.WriteAllText(file, GoogleEarthView.NetworkLinkKml(ViewUrl), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                app.Say("Google Earth: couldn't write the .kml file (" + e.Message + ")");
                return;
            }
            Application.OpenURL("file:///" + file.Replace('\\', '/'));
            app.Say("Google Earth Pro opens and follows the camera live (it needs Earth Pro installed; Shift + E opens the web version instead)");
            Debug.Log("EOSAT-1: Google Earth live view: " + file + "  (served at " + ViewUrl + ")");
        }

        public void OpenWeb()
        {
            Refresh();
            if (!last.Valid)
            {
                app.Say("Google Earth: no data yet");
                return;
            }
            Application.OpenURL(GoogleEarthView.WebUrl(last));
            app.Say(last.OnEarth ? "Google Earth (web): where the camera is looking right now"
                                 : "Google Earth (web): the camera points past the Earth, so this is the ground below the satellite");
        }

        // ------------------------------------------------------------------ the tiny web server Earth Pro reads
        bool StartServer()
        {
            if (thread != null && thread.IsAlive) return true;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
            }
            catch (Exception e)
            {
                app.Say("Google Earth: port " + port + " is busy (" + e.Message + ")");
                listener = null;
                return false;
            }
            stop = false;
            thread = new Thread(Serve) { IsBackground = true, Name = "EOSAT1 Google Earth link" };
            thread.Start();
            return true;
        }

        void Serve()
        {
            var buffer = new byte[4096];
            while (!stop)
            {
                TcpClient client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                    client.ReceiveTimeout = 2000;
                    client.SendTimeout = 2000;
                    NetworkStream ns = client.GetStream();
                    // read the request line and headers (Earth Pro sends a short GET)
                    var request = new StringBuilder();
                    while (request.Length < 8192)
                    {
                        int n = ns.Read(buffer, 0, buffer.Length);
                        if (n <= 0) break;
                        request.Append(Encoding.ASCII.GetString(buffer, 0, n));
                        if (request.ToString().Contains("\r\n\r\n")) break;
                    }
                    string first = request.ToString();
                    int eol = first.IndexOf('\r');
                    if (eol > 0) first = first.Substring(0, eol);
                    bool view = first.StartsWith("GET /view.kml", StringComparison.Ordinal);
                    bool master = first.StartsWith("GET / ", StringComparison.Ordinal) || first.StartsWith("GET /eosat1.kml", StringComparison.Ordinal);
                    string body = view ? (viewKml ?? GoogleEarthView.ViewKml(default(EarthViewResult), null))
                                : master ? GoogleEarthView.NetworkLinkKml(ViewUrl) : null;
                    byte[] payload = Encoding.UTF8.GetBytes(body ?? "not found\n");
                    string head = (body != null ? "HTTP/1.1 200 OK\r\n" : "HTTP/1.1 404 Not Found\r\n") +
                                  "Content-Type: " + (body != null ? "application/vnd.google-earth.kml+xml" : "text/plain") + "; charset=utf-8\r\n" +
                                  "Cache-Control: no-cache\r\nConnection: close\r\nContent-Length: " + payload.Length + "\r\n\r\n";
                    byte[] h = Encoding.ASCII.GetBytes(head);
                    ns.Write(h, 0, h.Length);
                    ns.Write(payload, 0, payload.Length);
                }
                catch (Exception)
                {
                    // a dropped or odd request: carry on with the next one (or stop, when closing)
                }
                finally
                {
                    if (client != null)
                    {
                        try { client.Close(); }
                        catch (Exception) { }
                    }
                }
            }
        }

        void OnDestroy()
        {
            stop = true;
            if (listener != null)
            {
                try { listener.Stop(); }
                catch (Exception) { }
            }
            if (thread != null && thread.IsAlive) thread.Join(500);
        }
    }
}
