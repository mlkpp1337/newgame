using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Net
{
    // Two-process check, enabled only by -smoketest host|client. Prints SMOKE lines and quits with 0 or 1.
    // Host: sees the remote player move, a far request rejected, a near one switch the lamp. Client: drives
    // its own player, uses the real Interactor raycast and sees the lamp state replicated back.
    public sealed class NetSmokeTest : MonoBehaviour
    {
        const float Timeout = 30;
        NetSession session;
        string role;
        int rejected, accepted;
        bool finished;

        public void Begin(NetSession owner, string testRole)
        {
            session = owner;
            role = testRole;
            Interactable.ServerResolved += Count;
            owner.manager.ClientManager.OnClientConnectionState += args =>
            {
                if (args.ConnectionState == FishNet.Transporting.LocalConnectionState.Stopped && !finished)
                    Finish(false, "disconnected before the test finished");
            };
            StartCoroutine(role == "host" ? Host() : Client());
        }

        void OnDestroy() => Interactable.ServerResolved -= Count;

        void Count(Interactable target, PlayerNet player, bool ok)
        {
            if (ok) accepted++; else rejected++;
            Debug.Log($"SMOKE server use of {target.name} by {(player ? player.DisplayName : "none")} accepted={ok}" + (ok ? "" : " " + Interactable.LastRejection));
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

        IEnumerator Host()
        {
            yield return Wait(() => PlayerNet.Local, Timeout, "host player");
            yield return Wait(() => PlayerNet.All.Any(p => !p.IsOwner), Timeout, "remote player");
            var remote = PlayerNet.All.First(p => !p.IsOwner);
            Vector3 start = remote.transform.position;
            Log($"remote spawned at {start} owner {remote.OwnerId}");
            yield return Wait(() => remote.DisplayName == "Client", 10, "remote name");
            Log("remote name " + remote.DisplayName);
            yield return Wait(() => Vector3.Distance(remote.transform.position, start) > 3, 20, "remote movement");
            Log($"remote moved {Vector3.Distance(remote.transform.position, start):0.00} m");
            var lamp = FindAnyObjectByType<NetSwitch>();
            yield return Wait(() => lamp.On, 20, "switch on");
            if (rejected < 1 || accepted < 1) {Finish(false, $"server decisions accepted={accepted} rejected={rejected}"); yield break;}
            Log($"switch on, accepted={accepted} rejected={rejected}");

            var crate = Prop("Crate", new Vector3(4.5f, 0, 1));
            var tv = Prop("Television", new Vector3(5, 0, 3.5f));
            var shove = Prop("Crate", new Vector3(-8, 0, -3));
            var can = Prop("Jerrycan", new Vector3(6.5f, 0, 1));
            var safe = Prop("Safe", new Vector3(7.2f, 0, 3.5f));
            Vector3 crateStart = crate.transform.position, shoveStart = shove.transform.position, safeStart = safe.transform.position;

            yield return Wait(() => crate.State == GrabState.Held, 30, "crate held");
            Log($"crate held by {Name(crate.Holder)} kinematic on host={crate.Body.isKinematic}");
            if (crate.Holder != remote || !crate.Body.isKinematic) {Finish(false, "crate authority on host"); yield break;}
            yield return Wait(() => crate.State == GrabState.Free, 20, "crate settled");
            yield return new WaitForSeconds(1);
            float thrown = Flat(crate.transform.position - crateStart);
            Log($"crate settled at {crate.transform.position} moved {thrown:0.00} m kinematic={crate.Body.isKinematic} owner={crate.Owner.IsValid}");
            if (thrown < 2 || crate.Body.isKinematic || crate.Owner.IsValid) {Finish(false, "crate not returned to server after throw"); yield break;}

            yield return Wait(() => tv.State == GrabState.Held, 20, "television held");
            Log($"television held by {Name(tv.Holder)}");
            yield return Screenshot(remote);
            yield return Wait(() => tv.State == GrabState.Free, 20, "television settled");
            Log($"television settled at {tv.transform.position}");

            float nudgeUntil = Time.realtimeSinceStartup + 20;
            while (Flat(shove.transform.position - shoveStart) <= .2f && Time.realtimeSinceStartup < nudgeUntil) yield return null;
            Log($"server nudges applied={Grabbable.NudgesApplied} rejected={Grabbable.NudgesRejected} last '{Grabbable.LastNudgeRejection}' shove kinematic={shove.Body.isKinematic} at {shove.transform.position}");
            if (Flat(shove.transform.position - shoveStart) <= .2f) {Finish(false, "crate nudged by walking"); yield break;}
            Log($"walk-in nudge moved crate {Flat(shove.transform.position - shoveStart):0.00} m");

            var fridgeDoor = Door("FridgeDoor");
            yield return Wait(() => fridgeDoor.IsOpen, 40, "fridge opened by client");
            Log("fridge opened by client");
            yield return new WaitForSeconds(.3f);
            yield return Screenshot(remote, "-fridge");
            yield return Wait(() => !fridgeDoor.IsOpen && Mathf.Abs(fridgeDoor.Angle) < 1, 20, "fridge closed by client");
            yield return new WaitForSeconds(.5f);
            NetDoor.ServerBurstOpenAll();
            float burstAt = Time.realtimeSinceStartup;
            yield return Wait(() => NetDoor.All.All(d => Mathf.Abs(d.Angle) > 95), 3, "all doors burst open on host");
            Log($"burst: {NetDoor.All.Count} doors open in {Time.realtimeSinceStartup - burstAt:0.00} s, locked door locked={Door("LockedDoor").Locked}");

            yield return Wait(() => can.State == GrabState.Held, 20, "jerrycan held");
            Log($"jerrycan held by {Name(can.Holder)}");
            yield return Wait(() => !PlayerNet.All.Any(p => !p.IsOwner), 15, "client leave");
            yield return new WaitForSeconds(2);
            if (!can || !can.IsSpawned) {Finish(false, "jerrycan despawned with its holder"); yield break;}
            Log($"after holder left jerrycan state={can.State} owner={can.Owner.IsValid} kinematic={can.Body.isKinematic} at {can.transform.position}");
            if (can.State != GrabState.Free || can.Owner.IsValid || can.Body.isKinematic) {Finish(false, "jerrycan not freed"); yield break;}
            if (safe.State != GrabState.Free || Flat(safe.transform.position - safeStart) > .01f) {Finish(false, "safe moved"); yield break;}
            if (rejected < 3) {Finish(false, $"expected far switch, safe and locked door rejections, got {rejected}"); yield break;}
            Log($"server decisions accepted={accepted} rejected={rejected}");
            Finish(true, "all host checks");
        }

        static Grabbable Prop(string kind, Vector3 near) => Grabbable.All.Where(g => g.name.StartsWith(kind))
            .OrderBy(g => Flat(g.transform.position - near)).First();
        static NetDoor Door(string name) => NetDoor.All.First(d => d.name == name);
        static Vector3 LeafCenter(NetDoor d) => d.leaf.bounds.center;
        public static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        static string Name(PlayerNet p) => p ? p.DisplayName : "none";

        IEnumerator Screenshot(PlayerNet remote, string suffix = "")
        {
            var shot = Environment.GetCommandLineArgs().SkipWhile(a => a != "-shot").Skip(1).FirstOrDefault();
            if (!string.IsNullOrEmpty(shot) && suffix.Length > 0)
                shot = Path.Combine(Path.GetDirectoryName(shot), Path.GetFileNameWithoutExtension(shot) + suffix + Path.GetExtension(shot));
            if (!Application.isBatchMode && !string.IsNullOrEmpty(shot))
            {
                PlayerNet.Local.Teleport(remote.transform.position + new Vector3(-3f, 0, -2.5f), 0);
                yield return null;
                PlayerNet.Local.LookAt(remote.transform.position + Vector3.up * 1.2f);
                yield return new WaitForSeconds(.5f);
                PlayerNet.Local.LookAt(remote.transform.position + Vector3.up * 1.2f);
                yield return new WaitForEndOfFrame();
                SaveView(PlayerNet.Local.View, shot);
                Log("screenshot " + shot + " exists=" + File.Exists(shot));
            }
        }

        // ScreenCapture and ImageConversion modules are disabled in this project, so write a 24-bit BMP by hand.
        public static void SaveView(Camera view, string path)
        {
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            var target = view.targetTexture;
            view.targetTexture = rt;
            view.Render();
            view.targetTexture = target;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = active;
            var pixels = tex.GetPixels32();
            Destroy(tex);
            rt.Release();
            Destroy(rt);
            int row = (w * 3 + 3) & ~3;
            using var file = new BinaryWriter(File.Create(path));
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

        IEnumerator Client()
        {
            yield return Wait(() => PlayerNet.Local, Timeout, "own player");
            var me = PlayerNet.Local;
            yield return new WaitForSeconds(1);
            Vector3 start = me.transform.position;
            float until = Time.time + 2;
            me.IntentOverride = () => new PlayerIntent {Move = Vector2.up, Sprint = Time.time < until};
            yield return new WaitForSeconds(2.5f);
            me.IntentOverride = () => default;
            float moved = Vector3.Distance(me.transform.position, start);
            if (moved < 3) {Finish(false, $"own movement {moved:0.00} m"); yield break;}
            Log($"moved {moved:0.00} m");

            var lamp = FindAnyObjectByType<NetSwitch>();
            if (!lamp) {Finish(false, "no switch in scene"); yield break;}
            float reach = lamp.ReachFrom(me.Eye);
            if (reach <= Interactable.ServerReach) {Finish(false, $"spawn too close to switch {reach:0.00}"); yield break;}
            lamp.RequestUse();
            yield return new WaitForSeconds(1.5f);
            if (lamp.On) {Finish(false, $"far request at {reach:0.00} m was accepted"); yield break;}
            Log($"far request at {reach:0.00} m left switch off");

            var face = lamp.transform.forward;
            Vector3 stand = lamp.transform.position + new Vector3(face.x, 0, face.z).normalized * 1.3f;
            stand.y = 0.05f;
            me.Teleport(stand, 0);
            yield return null;
            me.LookAt(lamp.GetComponentInChildren<Collider>().bounds.center);
            yield return new WaitForSeconds(.3f);
            var interactor = me.GetComponent<Interactor>();
            if (interactor.Focus != lamp) {Finish(false, "interactor did not focus the switch"); yield break;}
            Log("focus " + interactor.Focus.Prompt);
            interactor.Use();
            yield return Wait(() => lamp.On, 5, "switch replicated on");
            Log("switch state replicated to client");

            var carrier = me.GetComponent<Carrier>();
            var crate = Prop("Crate", new Vector3(4.5f, 0, 1));
            yield return Approach(me, new Vector3(4.5f, .05f, -.3f), crate);
            if (interactor.Focus != crate) {Finish(false, "no focus on crate"); yield break;}
            interactor.Use();
            yield return Wait(() => carrier.Held == crate, 5, "crate in hands");
            Log($"crate in hands, owner={crate.IsOwner} kinematic={crate.Body.isKinematic} prompt was '{crate.Prompt}'");
            if (!crate.IsOwner || crate.Body.isKinematic) {Finish(false, "holder does not simulate crate"); yield break;}
            me.LookAt(me.Eye + new Vector3(-5, -.6f, 0));
            yield return new WaitForSeconds(1);
            float lag = Vector3.Distance(crate.Body.worldCenterOfMass, carrier.HoldPoint);
            me.IntentOverride = () => new PlayerIntent {Move = Vector2.right};
            yield return new WaitForSeconds(1);
            me.IntentOverride = () => default;
            float walkLag = Vector3.Distance(crate.Body.worldCenterOfMass, carrier.HoldPoint);
            Log($"hold error standing {lag:0.00} m, after walking {walkLag:0.00} m, load factor {me.LoadFactor:0.00}");
            if (lag > .3f || walkLag > .8f || carrier.Held != crate) {Finish(false, "crate does not follow hold point"); yield break;}
            Vector3 release = crate.transform.position;
            yield return Press(me, new PlayerIntent {Throw = true});
            if (carrier.Held) {Finish(false, "throw did not release"); yield break;}
            yield return Wait(() => crate.State == GrabState.Free, 10, "crate settled after throw");
            yield return new WaitForSeconds(1);
            Log($"crate thrown {Flat(crate.transform.position - release):0.00} m, now at {crate.transform.position} owner={crate.IsOwner} kinematic={crate.Body.isKinematic}");
            if (Flat(crate.transform.position - release) < 2 || crate.IsOwner || !crate.Body.isKinematic) {Finish(false, "throw result"); yield break;}

            var tv = Prop("Television", new Vector3(5, 0, 3.5f));
            yield return Approach(me, new Vector3(5, .05f, 2.2f), tv);
            interactor.Use();
            yield return Wait(() => carrier.Held == tv, 5, "television in hands");
            float floorHeight = tv.Body.worldCenterOfMass.y;
            me.LookAt(me.Eye + new Vector3(0, -.2f, 2));
            yield return new WaitForSeconds(1.5f);
            float lifted = tv.Body.worldCenterOfMass.y - floorHeight;
            Log($"television in hands, lifted {lifted:0.00} m, load factor {me.LoadFactor:0.00}, hold error {Vector3.Distance(tv.Body.worldCenterOfMass, carrier.HoldPoint):0.00} m");
            if (me.LoadFactor > .8f || lifted < .8f) {Finish(false, "heavy prop not lifted or does not slow the carrier"); yield break;}
            release = tv.transform.position;
            yield return Press(me, new PlayerIntent {Throw = true});
            yield return Wait(() => tv.State == GrabState.Free, 10, "television settled");
            yield return new WaitForSeconds(.5f);
            Log($"heavy throw attempt moved television {Flat(tv.transform.position - release):0.00} m");
            if (Flat(tv.transform.position - release) > 1.5f) {Finish(false, "heavy prop was thrown"); yield break;}

            var safe = Prop("Safe", new Vector3(7.2f, 0, 3.5f));
            yield return Approach(me, new Vector3(7.2f, .05f, 2.2f), safe);
            Log($"safe focus={interactor.Focus == safe} canUse={safe.CanUse(me)} prompt '{safe.Prompt}'");
            if (interactor.Focus != safe || safe.CanUse(me)) {Finish(false, "safe focus or limit"); yield break;}
            interactor.Use();
            safe.RequestUse();
            yield return new WaitForSeconds(1);
            if (carrier.Held || safe.State != GrabState.Free) {Finish(false, "safe was lifted"); yield break;}

            var shove = Prop("Crate", new Vector3(-8, 0, -3));
            Vector3 shoveStart = shove.transform.position;
            me.Teleport(new Vector3(-8, .05f, -4.4f), 0);
            yield return null;
            me.IntentOverride = () => new PlayerIntent {Move = Vector2.up};
            yield return new WaitForSeconds(1.2f);
            me.IntentOverride = () => default;
            Log($"nudges sent {Grabbable.NudgesSent}, me at {me.transform.position}, crate at {shove.transform.position}");
            yield return Wait(() => Flat(shove.transform.position - shoveStart) > .2f, 5, "walk-in nudge seen on client");
            Log($"walk-in nudge moved crate {Flat(shove.transform.position - shoveStart):0.00} m");

            var door = Door("Door");
            yield return Look(me, new Vector3(10, .05f, 10.7f), LeafCenter(door));
            if (interactor.Focus != door) {Finish(false, "no focus on door"); yield break;}
            interactor.Use();
            yield return Wait(() => Mathf.Abs(door.Angle) > 95, 3, "door swung open");
            Log($"door '{door.Prompt}' angle {door.Angle:0} leaf at z {LeafCenter(door).z:0.00}");
            if (LeafCenter(door).z < 12.1f) {Finish(false, "door opened toward the player"); yield break;}
            me.IntentOverride = () => new PlayerIntent {Move = Vector2.up};
            yield return new WaitForSeconds(1.5f);
            me.IntentOverride = () => default;
            Log($"walked through the doorway to z {me.transform.position.z:0.00}");
            if (me.transform.position.z < 12.8f) {Finish(false, "doorway not passable"); yield break;}
            yield return Look(me, new Vector3(10, .05f, 13.4f), LeafCenter(door));
            interactor.Use();
            yield return Wait(() => Mathf.Abs(door.Angle) < 1, 3, "door closed from far side");
            yield return Look(me, new Vector3(10, .05f, 13.4f), LeafCenter(door));
            interactor.Use();
            yield return Wait(() => Mathf.Abs(door.Angle) > 95, 3, "door opened from far side");
            Log($"opened from far side, leaf at z {LeafCenter(door).z:0.00}");
            if (LeafCenter(door).z > 11.9f) {Finish(false, "door did not swing away from the far side"); yield break;}
            yield return Look(me, new Vector3(10, .05f, 12), LeafCenter(door));
            interactor.Use();
            Vector3 stance = me.transform.position;
            yield return new WaitForSeconds(1.5f);
            float shoved = Flat(me.transform.position - stance);
            Log($"standing in the doorway: angle {door.Angle:0} blocked={door.Blocked} player shifted {shoved:0.00} m");
            if (Mathf.Abs(door.Angle) < 15 || !door.Blocked || shoved > .05f) {Finish(false, "door did not stop at the player"); yield break;}
            me.Teleport(new Vector3(10, .05f, 13.4f), 180);
            yield return Wait(() => Mathf.Abs(door.Angle) < 1, 3, "door closed after the player stepped away");
            Log("door finished closing after the player stepped away");

            var lockedDoor = Door("LockedDoor");
            yield return Look(me, new Vector3(14, .05f, 10.7f), LeafCenter(lockedDoor));
            Log($"locked door focus={interactor.Focus == lockedDoor} canUse={lockedDoor.CanUse(me)} prompt '{lockedDoor.Prompt}'");
            if (interactor.Focus != lockedDoor || lockedDoor.CanUse(me)) {Finish(false, "locked door focus or lock"); yield break;}
            interactor.Use();
            lockedDoor.RequestUse();
            yield return new WaitForSeconds(1);
            if (Mathf.Abs(lockedDoor.Angle) > 1) {Finish(false, "locked door opened"); yield break;}

            var fridgeDoor = Door("FridgeDoor");
            yield return Look(me, new Vector3(10.4f, .05f, -4), LeafCenter(fridgeDoor));
            if (interactor.Focus != fridgeDoor) {Finish(false, "no focus on fridge"); yield break;}
            if (fridgeDoor.openLight.enabled) {Finish(false, "fridge light on while closed"); yield break;}
            interactor.Use();
            yield return Wait(() => fridgeDoor.Angle > 100, 3, "fridge open");
            Log($"fridge open angle {fridgeDoor.Angle:0}, light={fridgeDoor.openLight.enabled}");
            if (!fridgeDoor.openLight.enabled) {Finish(false, "fridge light stays off"); yield break;}
            var soda = Prop("Can", new Vector3(12, 0, -4));
            yield return Look(me, new Vector3(10.4f, .05f, -4), soda.Body.worldCenterOfMass);
            if (interactor.Focus != soda) {Finish(false, $"no focus on the can inside, focus {(interactor.Focus ? interactor.Focus.name : "none")}"); yield break;}
            interactor.Use();
            yield return Wait(() => carrier.Held == soda, 5, "can in hands");
            Log($"took the can from the fridge at {soda.transform.position}");
            yield return Press(me, new PlayerIntent {Drop = true});
            yield return Wait(() => soda.State == GrabState.Free, 8, "can settled");
            yield return Look(me, new Vector3(10.4f, .05f, -4), LeafCenter(fridgeDoor));
            if (interactor.Focus != fridgeDoor) {Finish(false, "no focus on open fridge door"); yield break;}
            interactor.Use();
            yield return Wait(() => Mathf.Abs(fridgeDoor.Angle) < 1, 3, "fridge closed");
            Log($"fridge closed, light={fridgeDoor.openLight.enabled}");
            if (fridgeDoor.openLight.enabled) {Finish(false, "fridge light stays on"); yield break;}

            yield return Wait(() => NetDoor.All.All(d => Mathf.Abs(d.Angle) > 95) && !lockedDoor.Locked, 10, "burst open seen on client");
            Log("all doors burst open, locked door unlocked");

            var can = Prop("Jerrycan", new Vector3(6.5f, 0, 1));
            yield return Approach(me, new Vector3(6.5f, .05f, -.2f), can);
            interactor.Use();
            yield return Wait(() => carrier.Held == can, 5, "jerrycan in hands");
            Log("leaving while holding the jerrycan");
            Finish(true, "all client checks");
        }

        public static IEnumerator Approach(PlayerNet me, Vector3 stand, Grabbable target)
        {
            me.Teleport(stand, 0);
            yield return null;
            me.LookAt(target.Body.worldCenterOfMass);
            yield return new WaitForSeconds(.4f);
            me.LookAt(target.Body.worldCenterOfMass);
            yield return null;
        }

        public static IEnumerator Look(PlayerNet me, Vector3 stand, Vector3 point)
        {
            me.Teleport(stand, 0);
            yield return null;
            me.LookAt(point);
            yield return new WaitForSeconds(.4f);
            me.LookAt(point);
            yield return null;
        }

        public static IEnumerator Press(PlayerNet me, PlayerIntent intent)
        {
            bool once = true;
            me.IntentOverride = () => {var i = once ? intent : default; once = false; return i;};
            yield return null;
            yield return null;
            me.IntentOverride = () => default;
        }
    }
}
