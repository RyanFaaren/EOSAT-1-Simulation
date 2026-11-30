// EOSAT-1 VR - "ask mission control": the headset's deployment requests (smo-vr/1 channel 3).
//
// With the Live link on, the deploy commands (keys 1, 2, 3, the laptop's buttons, the VR menu's
// SATELLITE page and the controllers' A / B) no longer say "commands go through mission control":
// they ASK it. The request appears on the MCS (log drawer -> VR requests); the flight director
// sends it as a real command or declines it, and the answer shows here as a message. If it was
// sent, the antenna or panel then deploys in the normal state stream (when the satellite is in a
// pass and the command works on board).
//
// The link to the MCS's request desk is opened only in Live link mode, next to the simulator's
// address (8100 -> 8104; ws 8101 -> 8105 /vr/requests; the course cloud .../vr -> .../vr/requests).
// Adds itself to the simulation at runtime.
using Eosat1.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class HeadsetRequests : MonoBehaviour
    {
        public EosatApp app;
        [Tooltip("Shown to the flight director with each request (up to 32 characters).")]
        public string team = "";
        [Tooltip("Sent with each request: why you are asking.")]
        public string reason = "from the EOSAT-1 VR headset";

        public static HeadsetRequests Current { get; private set; }
        public RequestBook Book { get { return book; } }
        public bool Linked { get { return client != null && client.Connected; } }
        /// <summary>True in Live link mode (requests are how deployments are asked for).</summary>
        public bool Active { get { return app != null && app.ActiveFeed == FeedKind.Tcp; } }
        public string Endpoint { get { return client != null ? client.Endpoint : ""; } }

        const string TeamKey = "eosat1.requests.team";
        readonly RequestBook book = new RequestBook();
        RequestClient client;
        string clientHost;
        int clientPort, seenConnects;
        bool saidDown;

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
            if (a == null || a.GetComponent<HeadsetRequests>() != null) return;
            a.gameObject.AddComponent<HeadsetRequests>().app = a;
        }

        void OnEnable()
        {
            Current = this;
            if (string.IsNullOrEmpty(team))
            {
                string machine = SystemInfo.deviceName;
                team = PlayerPrefs.GetString(TeamKey, "EOSAT-1 VR" + (string.IsNullOrEmpty(machine) ? "" : " " + machine));
                if (team.Length > 32) team = team.Substring(0, 32);
            }
        }

        void OnDisable()
        {
            StopClient();
            if (Current == this) Current = null;
        }

        void Update()
        {
            if (app == null) return;
            if (!Active)
            {
                StopClient();
                return;
            }
            if (client == null || clientHost != app.tcpHost || clientPort != app.tcpPort)
            {
                StopClient();
                clientHost = app.tcpHost;
                clientPort = app.tcpPort;
                client = new RequestClient { Host = clientHost, Port = clientPort };
                client.Start();
                seenConnects = 0;
                saidDown = false;
            }
            if (client.Connects != seenConnects)
            {
                seenConnects = client.Connects;
                client.Send(RequestBook.ListLine());   // what became of this connection's requests
                saidDown = false;
            }
            string line;
            int n = 0;
            while (n++ < 50 && client.TryReceive(out line))
            {
                string say = book.Handle(line, Time.unscaledTime);
                if (!string.IsNullOrEmpty(say)) app.Say(say);
            }
        }

        void StopClient()
        {
            if (client == null) return;
            client.Stop();
            client = null;
        }

        /// <summary>The request name for a sandbox deploy command, or null.</summary>
        public static string RequestFor(SandboxCommand cmd)
        {
            switch (cmd)
            {
                case SandboxCommand.DeployAntenna: return "deploy_antenna";
                case SandboxCommand.DeployWingMinusY: return "deploy_wing_my";   // smo-vr/1 axes: the headset's -Y wing
                case SandboxCommand.DeployWingPlusY: return "deploy_wing_py";
                default: return null;
            }
        }

        /// <summary>Ask mission control for a deployment. Says what happened.</summary>
        public void Ask(string request)
        {
            if (!Active)
            {
                app.Say("Requests to mission control need the Live link (M switches the source)");
                return;
            }
            if (client == null || !client.Connected)
            {
                app.Say("Can't reach mission control's request desk (" + Endpoint + "): is the MCS running?");
                saidDown = true;
                return;
            }
            if (book.Open(request))
            {
                app.Say("Already asked for the " + RequestBook.Plain(request) + ": waiting for the flight director");
                return;
            }
            client.Send(book.Ask(request, team, reason, Time.unscaledTime));
            app.Say("Asking mission control to deploy the " + RequestBook.Plain(request) + "...");
        }

        /// <summary>One line for a button: "ASKED", "PENDING", "SENT"... or "" when never asked.</summary>
        public string StateOf(string request)
        {
            RequestEntry e = book.Get(request);
            return e == null ? "" : (e.State == "ASKING" ? "ASKED" : e.State);
        }
    }
}
