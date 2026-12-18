using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using Net;
using UnityEngine;

namespace Prologue
{
    // Adds the prologue layer to the network test scene: director, zones and marks, house mains, yard generator.
    public static class PrologueSetup
    {

        static Transform Mark(string name, Transform parent, Vector3 at, float yaw = 0)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            return t;
        }

        static PrologueZone Zone(string name, Transform parent, Vector3 center, Vector3 size)
        {
            var zone = Mark(name, parent, center).gameObject.AddComponent<PrologueZone>();
            zone.size = size;
            return zone;
        }

        static Light Ceiling(string name, Transform parent, Vector3 at)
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

        public static void Build(NetworkObject suitcasePrefab, Material body, Material lit, Material dark)
        {
            var root = new GameObject("Prologue").transform;

            var grid = new GameObject("PowerGrid");
            grid.transform.SetParent(root, false);
            grid.AddComponent<NetworkObject>();
            var mains = grid.AddComponent<PowerGrid>();
            mains.lights = new[] {Ceiling("HouseLight", grid.transform, new Vector3(0, 2.8f, -4)), Ceiling("HouseLight", grid.transform, new Vector3(8, 2.8f, 4))};

            var gen = new GameObject("Generator");
            gen.transform.SetParent(root, false);
            gen.transform.position = TestLayout.GeneratorAt;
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
            d.houseCenter = Mark("HouseCenter", marks, TestLayout.HouseCenter);
            d.strangerStop = Mark("StrangerStop", marks, new Vector3(11.5f, 0, 18));
            d.frontDoor = Mark("FrontDoor", marks, new Vector3(10, 0, 12.6f));
            d.suitcaseDrop = Mark("SuitcaseDrop", marks, TestLayout.SuitcaseDrop);
            d.creatureSpawn = Mark("CreatureSpawn", marks, new Vector3(-15, 0, 18));
            d.rescuePoint = Mark("RescuePoint", marks, TestLayout.RescueAt, 180);
            d.returnPoints = TestLayout.ReturnAt.Select((p, i) => Mark("ReturnPoint " + (i + 1), marks, p)).ToArray();
            d.house = Zone("HouseZone", marks, new Vector3(0, 2, -4), new Vector3(40, 4, 32));
            d.front = Zone("FrontZone", marks, new Vector3(11.5f, 1.5f, 14.5f), new Vector3(7, 4, 5));
            d.escape = Zone("EscapeZone", marks, new Vector3(17.5f, 1.5f, 17.5f), new Vector3(5, 4, 5));
            d.leashRadius = TestLayout.LeashRadius;
            d.suitcasePrefab = suitcasePrefab;
            d.generator = generator;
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
                if (new Vector2(p.position.x - TestLayout.HouseCenter.x, p.position.z - TestLayout.HouseCenter.z).magnitude >= d.leashRadius) problems.Add(p.name + " outside the leash");
        }
    }
}
