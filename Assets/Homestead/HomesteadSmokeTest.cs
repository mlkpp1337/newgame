using System;
using System.Collections;
using System.IO;
using System.Linq;
using Net;
using UnityEngine;
using UnityEngine.UI;

namespace Homestead
{
    // Checks of the game build, enabled only by -smoketest game-lobby | game-host | game-client. Prints SMOKE lines, quits 0 or 1.
    // game-lobby: drives the real menu buttons (host page, start), captures the screen at each step (-shots <folder>).
    // game-host / game-client: two processes; the client spawns on the ground, walks, opens the front door through the
    // server, enters the house and is refused by the locked gate; the host sees all of it replicated.
    public sealed class HomesteadSmokeTest : MonoBehaviour
    {
        const float Timeout = 40;
        static readonly Vector3 FrontDoorStand = new(-3, HomesteadLayout.Floor + .05f, .7f), InsideStand = new(-3, HomesteadLayout.Floor + .05f, 4);
        NetSession session;
        string role, shots;
        bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var r = NetSession.Arg("-smoketest");
            if (r != "game-lobby" && r != "game-host" && r != "game-client") return;
            var s = FindAnyObjectByType<NetSession>();
            if (!s) {Debug.Log("SMOKE FAIL no NetSession in scene"); Application.Quit(1); return;}
            var test = s.gameObject.AddComponent<HomesteadSmokeTest>();
            test.session = s;
            test.role = r;
            test.shots = NetSession.Arg("-shots");
            if (r != "game-lobby")
                s.manager.ClientManager.OnClientConnectionState += args =>
                {
                    if (args.ConnectionState == FishNet.Transporting.LocalConnectionState.Stopped && !test.finished && r == "game-client")
                        test.Finish(false, "disconnected before the test finished");
                };
            test.StartCoroutine(r == "game-lobby" ? test.Lobby() : r == "game-host" ? test.Host() : test.Client());
        }

        static void Log(string line) => Debug.Log("SMOKE " + line);

        void Finish(bool pass, string reason)
        {
            if (finished) return;
            finished = true;
            Log((pass ? "PASS " : "FAIL ") + role + " " + reason);
            StopAllCoroutines();
            session.Leave();
            Application.Quit(pass ? 0 : 1);
        }

        IEnumerator Wait(Func<bool> condition, float seconds, string what)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > until) {Finish(false, "timeout: " + what); yield break;}
                yield return null;
            }
        }

        // Back buffer read at the end of the frame, so the overlay menu is in the picture. 24-bit BMP (no ImageConversion module).
        IEnumerator Capture(string name)
        {
            if (string.IsNullOrEmpty(shots) || Application.isBatchMode) yield break;
            yield return new WaitForEndOfFrame();
            int w = Screen.width, h = Screen.height;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            var pixels = tex.GetPixels32();
            Destroy(tex);
            Directory.CreateDirectory(shots);
            string path = Path.Combine(shots, name + ".bmp");
            int row = (w * 3 + 3) & ~3;
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write((ushort)0x4D42); file.Write(54 + row * h); file.Write(0); file.Write(54);
                file.Write(40); file.Write(w); file.Write(h); file.Write((ushort)1); file.Write((ushort)24);
                file.Write(0); file.Write(row * h); file.Write(2835); file.Write(2835); file.Write(0); file.Write(0);
                var line = new byte[row];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        var p = pixels[y * w + x];
                        line[x * 3] = p.b; line[x * 3 + 1] = p.g; line[x * 3 + 2] = p.r;
                    }
                    file.Write(line);
                }
            }
            Log($"screenshot {path} {w}x{h}");
        }

        static Button FindButton(string label) =>
            FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(b => b.name == label);

        static bool Grounded(Transform t, out float gap)
        {
            gap = float.PositiveInfinity;
            if (!Physics.Raycast(t.position + Vector3.up * .5f, Vector3.down, out var hit, 3, ~0, QueryTriggerInteraction.Ignore)) return false;
            gap = t.position.y - hit.point.y;
            return Mathf.Abs(gap) < .2f;
        }

        IEnumerator Lobby()
        {
            yield return new WaitForSeconds(2);
            if (session.Online) {Finish(false, "online before any button"); yield break;}
            yield return Capture("1-lobby");
            var create = FindButton("Создать игру");
            if (!create) {Finish(false, "no Создать игру button"); yield break;}
            create.onClick.Invoke();
            yield return new WaitForSeconds(.5f);
            var start = FindButton("Запустить");
            if (!start) {Finish(false, "host page did not open"); yield break;}
            yield return Capture("2-host-page");
            start.onClick.Invoke();
            yield return Wait(() => PlayerNet.Local, Timeout, "own player after Запустить");
            Log($"hosted on port {session.port}, player at {PlayerNet.Local.transform.position}");
            yield return new WaitForSeconds(2.5f);
            if (FindButton("Запустить") || FindButton("Продолжить")) {Finish(false, "menu still visible in game"); yield break;}
            yield return Capture("3-in-game");
            PlayerNet.Local.Teleport(new Vector3(-2.2f, HomesteadLayout.Floor + .05f, 3.4f), -60);
            yield return new WaitForSeconds(1.5f);
            yield return Capture("4-living-room");
            Cursor.lockState = CursorLockMode.None;
            yield return new WaitForSeconds(.5f);
            if (!FindButton("Продолжить")) {Finish(false, "pause menu did not open"); yield break;}
            yield return Capture("5-pause");
            FindButton("Продолжить").onClick.Invoke();
            yield return new WaitForSeconds(.3f);
            if (FindButton("Продолжить")) {Finish(false, "pause menu did not close"); yield break;}
            Cursor.lockState = CursorLockMode.None;
            yield return new WaitForSeconds(.5f);
            if (!FindButton("Отключиться")) {Finish(false, "no Отключиться in pause"); yield break;}
            FindButton("Отключиться").onClick.Invoke();
            yield return Wait(() => !session.Online && FindButton("Создать игру"), 10, "back to the lobby after Отключиться");
            Finish(true, "lobby, host, pause and disconnect");
        }

        IEnumerator Host()
        {
            yield return Wait(() => PlayerNet.Local, Timeout, "host player");
            if (!Grounded(PlayerNet.Local.transform, out var gap)) {Finish(false, $"host spawn not on ground, gap {gap}"); yield break;}
            yield return Wait(() => PlayerNet.All.Any(p => !p.IsOwner), Timeout, "remote player");
            var remote = PlayerNet.All.First(p => !p.IsOwner);
            Vector3 start = remote.transform.position;
            yield return Wait(() => remote.DisplayName == "Client", 10, "remote name");
            Log($"remote {remote.DisplayName} spawned at {start}");
            yield return Capture("host-spawn");
            var front = NetDoor.All.FirstOrDefault(d => d.name == "FrontDoor");
            var gate = NetDoor.All.FirstOrDefault(d => d.name == "Gate");
            if (!front || !gate || !gate.Locked) {Finish(false, "front door or locked gate missing"); yield break;}
            yield return Wait(() => Vector3.Distance(remote.transform.position, start) > 1.5f, 20, "remote movement");
            Log($"remote walked {Vector3.Distance(remote.transform.position, start):0.00} m");
            yield return Wait(() => front.IsOpen, 20, "front door opened by the client");
            Log("front door opened by the client");
            yield return Wait(() => remote.transform.position.z > 3, 20, "client inside the house");
            Log($"client inside at {remote.transform.position}");
            PlayerNet.Local.Teleport(new Vector3(-5, HomesteadLayout.Floor + .05f, 3.2f), 30);
            yield return new WaitForSeconds(.6f);
            PlayerNet.Local.LookAt(remote.transform.position + Vector3.up * 1.4f);
            yield return new WaitForSeconds(.6f);
            yield return Capture("host-sees-client-inside");
            yield return Wait(() => !PlayerNet.All.Any(p => p && !p.IsOwner), 30, "client to finish and leave");
            if (gate.IsOpen || !gate.Locked) {Finish(false, "gate opened"); yield break;}
            Finish(true, "client replicated: spawn, walk, door, inside; gate held");
        }

        IEnumerator Client()
        {
            yield return Wait(() => PlayerNet.Local, Timeout, "own player");
            var me = PlayerNet.Local;
            yield return new WaitForSeconds(1);
            if (!Grounded(me.transform, out var gap)) {Finish(false, $"spawn not on ground, gap {gap}"); yield break;}
            Log($"spawned on ground at {me.transform.position}");
            Vector3 start = me.transform.position;
            me.IntentOverride = () => new PlayerIntent {Move = Vector2.up};
            yield return new WaitForSeconds(1.5f);
            me.IntentOverride = () => default;
            float walked = Vector3.Distance(me.transform.position, start);
            if (walked < 1.5f) {Finish(false, $"walked only {walked:0.00} m"); yield break;}
            Log($"walked {walked:0.00} m to {me.transform.position}");

            var front = NetDoor.All.FirstOrDefault(d => d.name == "FrontDoor");
            if (!front) {Finish(false, "no front door"); yield break;}
            yield return NetSmokeTest.Look(me, FrontDoorStand, front.leaf.bounds.center);
            yield return NetSmokeTest.Press(me, new PlayerIntent {Use = true});
            yield return Wait(() => front.IsOpen, 5, "front door open");
            Log("front door open");
            yield return new WaitForSeconds(1.2f);
            me.Teleport(InsideStand, 0);
            yield return new WaitForSeconds(1);
            if (!Grounded(me.transform, out gap) || me.transform.position.y < HomesteadLayout.Floor - .1f) {Finish(false, $"not standing on the house floor, gap {gap}"); yield break;}
            Log($"inside on the floor at {me.transform.position}");
            yield return new WaitForSeconds(2.5f);

            var gate = NetDoor.All.FirstOrDefault(d => d.name == "Gate");
            if (!gate) {Finish(false, "no gate"); yield break;}
            yield return NetSmokeTest.Look(me, new Vector3(10.75f, .05f, HomesteadLayout.LotS + 1.6f), gate.leaf.bounds.center);
            yield return NetSmokeTest.Press(me, new PlayerIntent {Use = true});
            yield return new WaitForSeconds(1.5f);
            if (gate.IsOpen) {Finish(false, "locked gate opened"); yield break;}
            Log("gate stayed locked");
            Finish(true, "all client checks");
        }
    }
}
