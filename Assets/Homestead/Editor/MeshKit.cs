using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Homestead
{
    // Accumulates triangles for one material. UVs are world metres projected on each face's own axes,
    // so textures tile at a fixed physical size and continue seamlessly across neighbouring pieces.
    public sealed class MeshBuilder
    {
        readonly List<Vector3> vertices = new(), normals = new();
        readonly List<Vector2> uvs = new();
        readonly List<int> triangles = new();

        public int VertexCount => vertices.Count;

        static Vector2 Project(Vector3 p, Vector3 normal)
        {
            Vector3 n = normal.normalized;
            Vector3 u = Mathf.Abs(n.y) > .7f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized;
            Vector3 v = Vector3.Cross(n, u).normalized;
            if (Mathf.Abs(n.y) > .7f) v = Vector3.forward;
            return new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v));
        }

        // Quad a-b-c-d counter-clockwise seen from the front (normal side), as on a map seen from above.
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3? uvNormal = null)
        {
            Vector3 n = Vector3.Cross(d - a, b - a).normalized;
            if (n == Vector3.zero) return;
            Vector3 pn = uvNormal ?? n;
            int i = vertices.Count;
            foreach (var p in new[] {a, b, c, d})
            {
                vertices.Add(p);
                normals.Add(n);
                uvs.Add(Project(p, pn));
            }
            triangles.AddRange(new[] {i, i + 2, i + 1, i, i + 3, i + 2});
        }

        // Same winding as Quad: counter-clockwise seen from the front.
        public void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(c - a, b - a).normalized;
            if (n == Vector3.zero) return;
            int i = vertices.Count;
            foreach (var p in new[] {a, b, c})
            {
                vertices.Add(p);
                normals.Add(n);
                uvs.Add(Project(p, n));
            }
            triangles.AddRange(new[] {i, i + 2, i + 1});
        }

        // Axis box (in the frame of `rotation`) centred at `center`.
        public void Box(Vector3 center, Vector3 size, Quaternion rotation)
        {
            Vector3 h = size * .5f;
            Vector3 P(float x, float y, float z) => center + rotation * new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1));
            Quad(P(-1, -1, 1), P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1));
            Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1));
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1), P(-1, -1, -1));
            Quad(P(1, -1, 1), P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1));
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1));
        }

        public void Box(Vector3 center, Vector3 size) => Box(center, size, Quaternion.identity);

        // Slab with top face a-b-c-d (counter-clockwise from above) and the given thickness below it.
        public void Slab(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thickness)
        {
            Vector3 n = Vector3.Cross(d - a, b - a).normalized;
            Vector3 o = -n * thickness;
            Quad(a, b, c, d);
            Quad(d + o, c + o, b + o, a + o);
            Quad(a + o, b + o, b, a);
            Quad(b + o, c + o, c, b);
            Quad(c + o, d + o, d, c);
            Quad(d + o, a + o, a, d);
        }

        public void Cylinder(Vector3 bottom, float radiusBottom, float radiusTop, float height, int sides, Quaternion? rotation = null, bool caps = true)
        {
            var r = rotation ?? Quaternion.identity;
            Vector3 up = r * Vector3.up * height;
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2 / sides, a1 = (s + 1) * Mathf.PI * 2 / sides;
                Vector3 d0 = r * new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = r * new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 b0 = bottom + d0 * radiusBottom, b1 = bottom + d1 * radiusBottom;
                Vector3 t0 = bottom + up + d0 * radiusTop, t1 = bottom + up + d1 * radiusTop;
                Vector3 side = (d0 + d1).normalized;
                if (radiusTop > .0001f) Quad(b0, b1, t1, t0, side);
                else Triangle(b0, b1, t0);
                if (caps && radiusTop > .0001f) Triangle(bottom + up, t0, t1);
                if (caps) Triangle(bottom, b1, b0);
            }
        }

        public void Cone(Vector3 bottom, float radius, float height, int sides, float twist = 0, bool cap = true)
        {
            Vector3 apex = bottom + Vector3.up * height;
            for (int s = 0; s < sides; s++)
            {
                float a0 = twist + s * Mathf.PI * 2 / sides, a1 = twist + (s + 1) * Mathf.PI * 2 / sides;
                Vector3 b0 = bottom + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radius;
                Vector3 b1 = bottom + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radius;
                Triangle(b0, b1, apex);
                if (cap) Triangle(bottom, b1, b0);
            }
        }

        // Low-poly ellipsoid (lat/long), smooth normals.
        public void Blob(Vector3 center, Vector3 radii, int slices = 8, int stacks = 5)
        {
            int start = vertices.Count;
            for (int st = 0; st <= stacks; st++)
            {
                float phi = Mathf.PI * st / stacks;
                for (int sl = 0; sl <= slices; sl++)
                {
                    float theta = Mathf.PI * 2 * sl / slices;
                    var n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    var p = center + Vector3.Scale(n, radii);
                    vertices.Add(p);
                    normals.Add(new Vector3(n.x / radii.x, n.y / radii.y, n.z / radii.z).normalized);
                    uvs.Add(new Vector2(theta * radii.x, phi * radii.y));
                }
            }
            for (int st = 0; st < stacks; st++)
            for (int sl = 0; sl < slices; sl++)
            {
                int a = start + st * (slices + 1) + sl, b = a + slices + 1;
                triangles.AddRange(new[] {a, a + 1, b, a + 1, b + 1, b});
            }
        }

        public Mesh ToMesh(string name, bool tangents = true)
        {
            var mesh = new Mesh {name = name, indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16};
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            if (tangents) mesh.RecalculateTangents();
            return mesh;
        }
    }

    // Groups builders by material and turns them into renderers under one parent.
    public sealed class Batch
    {
        readonly Dictionary<Material, MeshBuilder> builders = new();
        readonly List<Material> order = new();

        public MeshBuilder this[Material material]
        {
            get
            {
                if (!builders.TryGetValue(material, out var b))
                {
                    builders[material] = b = new MeshBuilder();
                    order.Add(material);
                }
                return b;
            }
        }

        public List<GameObject> Emit(string name, Transform parent, List<Mesh> store, ShadowCastingMode shadows = ShadowCastingMode.On, bool tangents = true)
        {
            var made = new List<GameObject>();
            foreach (var material in order)
            {
                var b = builders[material];
                if (b.VertexCount == 0) continue;
                var mesh = b.ToMesh(name + " " + material.name, tangents);
                store.Add(mesh);
                var go = new GameObject(name + " " + material.name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = shadows;

                made.Add(go);
            }
            return made;
        }
    }
}
