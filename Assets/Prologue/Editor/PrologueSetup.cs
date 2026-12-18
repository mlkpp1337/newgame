using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using Net;
using UnityEngine;

namespace Prologue
{
    // Where the prologue happens in one scene: marks, zones, mains and generator placement.
    public sealed class PrologueSite
    {
        public Vector3 houseCenter, strangerStop, frontDoor, suitcaseDrop, creatureSpawn, rescueAt, generatorAt;
        public float rescueYaw, generatorYaw, leashRadius;
        public Vector3[] returnAt;
        public (Vector3 center, Vector3 size) house, front, escape;
        public Light[] lights;
        public GameObject[] poweredOnly = {}, unpoweredOnly = {};

        // The grey network test scene (TestLayout): house south of the doorway wall, yard north of it.
        public static PrologueSite TestScene(Transform lightParent) => new()
        {
            houseCenter = TestLayout.HouseCenter, strangerStop = new(11.5f, 0, 18), frontDoor = new(10, 0, 12.6f),
            suitcaseDrop = TestLayout.SuitcaseDrop, creatureSpawn = new(-15, 0, 18), rescueAt = TestLayout.RescueAt, rescueYaw = 180,
            generatorAt = TestLayout.GeneratorAt, returnAt = TestLayout.ReturnAt, leashRadius = TestLayout.LeashRadius,
            house = (new(0, 2, -4), new(40, 4, 32)), front = (new(11.5f, 1.5f, 14.5f), new(7, 4, 5)), escape = (new(17.5f, 1.5f, 17.5f), new(5, 4, 5)),
            lights = new[] {PrologueSetup.Ceiling("HouseLight", lightParent, new Vector3(0, 2.8f, -4)), PrologueSetup.Ceiling("HouseLight", lightParent, new Vector3(8, 2.8f, 4))},
        };
    }

    // Adds the prologue layer to a scene: director, zones and marks, house mains, yard generator.
    public static class PrologueSetup
    {
        static Transform Mark(string name, Transform parent, Vector3 at, float yaw = 0)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            return t;
        }

        static PrologueZone Zone(string name, Transform parent, (Vector3 center, Vector3 size) box)
        {
            var zone = Mark(name, parent, box.center).gameObject.AddComponent<PrologueZone>();
            zone.size = box.size;
            return zone;
        }

        public static Light Ceiling(string name, Transform parent, Vector3 at)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.position = at;
            l.type = LightType.Point;
            l.range = 10;
            l.intensity = 3;
            l.color = new Color(1f, .86f, .65f);
            return l;
        }

        public static PrologueDirector Build(PrologueSite site, NetworkObject suitcasePrefab, Material body, Material lit, Material dark)
        {
            var root = new GameObject("Prologue").transform;

            var grid = new GameObject("PowerGrid");
            grid.transform.SetParent(root, false);
            grid.AddComponent<NetworkObject>();
            var mains = grid.AddComponent<PowerGrid>();
            mains.lights = site.lights;
            mains.poweredOnly = site.poweredOnly;
            mains.unpoweredOnly = site.unpoweredOnly;
            foreach (var l in site.lights.Where(l => !l.transform.parent)) l.transform.SetParent(grid.transform, true);

            var gen = new GameObject("Generator");
            gen.transform.SetParent(root, false);
            gen.transform.SetPositionAndRotation(site.generatorAt, Quaternion.Euler(0, site.generatorYaw, 0));
            gen.AddComponent<NetworkObject>();
            var generator = gen.AddComponent<NetGenerator>();
            NetSetup.Block("Body", gen.transform, new Vector3(0, .4f, 0), new Vector3(1, .8f, .6f), body);
            var bulb = NetSetup.Block("Indicator", gen.transform, new Vector3(.3f, .85f, -.25f), Vector3.one * .08f, dark, false);
            var glow = new GameObject("IndicatorLight").AddComponent<Light>();
            glow.transform.SetParent(bulb.transform.parent, false);
            glow.transform.localPosition = new Vector3(.3f, 1f, -.4f);
            glow.type = LightType.Point;
            glow.range = 3;
            glow.intensity = 2;
            glow.color = new Color(1f, .35f, .2f);
            generator.indicator = glow;
            generator.lamp = bulb.GetComponent<Renderer>();
            generator.litMaterial = lit;
            generator.darkMaterial = dark;

            var obj = new GameObject("PrologueDirector");
            obj.transform.SetParent(root, false);
            obj.AddComponent<NetworkObject>();
            var d = obj.AddComponent<PrologueDirector>();
            var marks = new GameObject("Marks").transform;
            marks.SetParent(root, false);
            d.houseCenter = Mark("HouseCenter", marks, site.houseCenter);
            d.strangerStop = Mark("StrangerStop", marks, site.strangerStop);
            d.frontDoor = Mark("FrontDoor", marks, site.frontDoor);
            d.suitcaseDrop = Mark("SuitcaseDrop", marks, site.suitcaseDrop);
            d.creatureSpawn = Mark("CreatureSpawn", marks, site.creatureSpawn);
            d.rescuePoint = Mark("RescuePoint", marks, site.rescueAt, site.rescueYaw);
            d.returnPoints = site.returnAt.Select((p, i) => Mark("ReturnPoint " + (i + 1), marks, p)).ToArray();
            d.house = Zone("HouseZone", marks, site.house);
            d.front = Zone("FrontZone", marks, site.front);
            d.escape = Zone("EscapeZone", marks, site.escape);
            d.leashRadius = site.leashRadius;
            d.suitcasePrefab = suitcasePrefab;
            d.generator = generator;
            return d;
        }

        public static void Verify(IEnumerable<NetworkObject> sceneObjects, IList<NetworkObject> registered, List<string> problems)
        {
            var list = sceneObjects.ToList();
            var d = list.Select(n => n.GetComponent<PrologueDirector>()).SingleOrDefault(x => x);
            if (!d) {problems.Add("no PrologueDirector"); return;}
            if (!d.houseCenter || !d.rescuePoint || !d.suitcaseDrop || !d.house || !d.front || !d.escape || d.returnPoints.Length == 0 || !d.generator)
                problems.Add("director references incomplete");
            if (!d.suitcasePrefab || !d.suitcasePrefab.GetComponent<Grabbable>() || !registered.Contains(d.suitcasePrefab))
                problems.Add("suitcase prefab missing or not registered");
            var grid = list.Select(n => n.GetComponent<PowerGrid>()).SingleOrDefault(x => x);
            if (!grid || grid.lights.Length == 0 || grid.lights.Any(l => !l)) problems.Add("power grid incomplete");
            if (d.house.Contains(d.suitcaseDrop.position) || !d.house.Contains(d.houseCenter.position)) problems.Add("suitcase drop must be outside the house zone");
            if (!d.escape.Contains(d.rescuePoint.position)) problems.Add("rescue point outside the escape zone");
            foreach (var p in d.returnPoints)
                if (new Vector2(p.position.x - d.houseCenter.position.x, p.position.z - d.houseCenter.position.z).magnitude >= d.leashRadius)
                    problems.Add(p.name + " outside the leash");
        }
    }
}
