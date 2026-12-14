using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    /// <summary>Small CPU mesh accumulator used to batch city geometry by shared material.</summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();

        public int VertexCount => vertices.Count;
        public int TriangleCount => triangles.Count / 3;
        public bool IsEmpty => triangles.Count == 0;

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            normals.Add(normal); normals.Add(normal); normals.Add(normal);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
        }

        public void AddQuad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            normals.Add(normal); normals.Add(normal); normals.Add(normal); normals.Add(normal);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

        public void AddBox(Vector3 center, Vector3 size, float yawDegrees = 0f, float uvMetresPerTile = 4f)
        {
            Vector3 half = size * 0.5f;
            Quaternion rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            Vector3 p000 = center + rotation * new Vector3(-half.x, -half.y, -half.z);
            Vector3 p001 = center + rotation * new Vector3(-half.x, -half.y, half.z);
            Vector3 p010 = center + rotation * new Vector3(-half.x, half.y, -half.z);
            Vector3 p011 = center + rotation * new Vector3(-half.x, half.y, half.z);
            Vector3 p100 = center + rotation * new Vector3(half.x, -half.y, -half.z);
            Vector3 p101 = center + rotation * new Vector3(half.x, -half.y, half.z);
            Vector3 p110 = center + rotation * new Vector3(half.x, half.y, -half.z);
            Vector3 p111 = center + rotation * new Vector3(half.x, half.y, half.z);

            float uX = Mathf.Max(0.01f, size.x / uvMetresPerTile);
            float uZ = Mathf.Max(0.01f, size.z / uvMetresPerTile);
            float vY = Mathf.Max(0.01f, size.y / uvMetresPerTile);
            Vector2 uv0 = Vector2.zero;
            Vector2 uvX = new Vector2(uX, 0f);
            Vector2 uvZ = new Vector2(uZ, 0f);
            Vector2 uvY = new Vector2(0f, vY);
            Vector2 uvXY = new Vector2(uX, vY);
            Vector2 uvZY = new Vector2(uZ, vY);

            AddQuad(p001, p101, p111, p011, uv0, uvX, uvXY, uvY); // +Z
            AddQuad(p100, p000, p010, p110, uv0, uvX, uvXY, uvY); // -Z
            AddQuad(p101, p100, p110, p111, uv0, uvZ, uvZY, uvY); // +X
            AddQuad(p000, p001, p011, p010, uv0, uvZ, uvZY, uvY); // -X
            AddQuad(p010, p011, p111, p110, Vector2.zero, new Vector2(0f, uZ), new Vector2(uX, uZ), new Vector2(uX, 0f));
            AddQuad(p001, p000, p100, p101, Vector2.zero, new Vector2(0f, uZ), new Vector2(uX, uZ), new Vector2(uX, 0f));
        }

        public void AddCylinder(Vector3 center, float radius, float height, int segments = 8)
        {
            segments = Mathf.Clamp(segments, 3, 32);
            float half = height * 0.5f;
            Vector3 topCenter = center + Vector3.up * half;
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.PI * 2f * i / segments;
                float a1 = Mathf.PI * 2f * (i + 1) / segments;
                Vector3 r0 = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 r1 = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                float u0 = (float)i / segments;
                float u1 = (float)(i + 1) / segments;
                AddQuad(center + r0 - Vector3.up * half, center + r0 + Vector3.up * half,
                    center + r1 + Vector3.up * half, center + r1 - Vector3.up * half,
                    new Vector2(u0, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f));
                AddTriangle(topCenter, topCenter + r1, topCenter + r0,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f),
                    new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f));
            }
        }

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh
            {
                name = name,
                indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
