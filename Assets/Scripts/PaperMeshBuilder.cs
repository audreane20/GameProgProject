using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a realistic, subdivided 3D curved and dog-eared piece of hospital paper
/// in Unity's left-handed local space (0.26m wide x 0.34m tall, +Z facing into room).
/// </summary>
public static class PaperMeshBuilder
{
    public const float SheetWidth = 0.26f;
    public const float SheetHeight = 0.34f;
    private const int SegX = 12;
    private const int SegY = 16;
    private const float HalfThickness = 0.0012f;

    private static Mesh cachedRuntimeMesh;

    public static Mesh GetOrCreateRuntimeMesh()
    {
        if (cachedRuntimeMesh == null)
        {
            cachedRuntimeMesh = CreatePaperMesh();
            cachedRuntimeMesh.hideFlags = HideFlags.DontSave;
        }
        return cachedRuntimeMesh;
    }

    public static bool HasValidFrontNormals(Mesh mesh)
    {
        if (mesh == null || mesh.vertexCount == 0)
            return false;

        Vector3[] normals = mesh.normals;
        if (normals == null || normals.Length == 0)
            return false;

        return normals[0].z > 0.5f;
    }

    public static Mesh CreatePaperMesh()
    {
        Mesh mesh = new Mesh();
        mesh.name = "HospitalPaperSheetMesh";

        int cols = SegX + 1;
        int rows = SegY + 1;
        int gridCount = cols * rows;

        List<Vector3> verts = new List<Vector3>(gridCount * 2);
        List<Vector2> uvs = new List<Vector2>(gridCount * 2);
        List<int> tris = new List<int>(SegX * SegY * 12);

        // Front layer (+Z, facing room) and Back layer (-Z, facing wall).
        // Front UV.x is 1 - u so text reads left-to-right when looked at from +Z toward -Z.
        for (int side = 0; side < 2; side++)
        {
            float zOffset = side == 0 ? HalfThickness : -HalfThickness;
            for (int j = 0; j < rows; j++)
            {
                float v = (float)j / SegY;
                for (int i = 0; i < cols; i++)
                {
                    float u = (float)i / SegX;
                    float x = (u - 0.5f) * SheetWidth;
                    float y = (v - 0.5f) * SheetHeight;
                    float z = EvaluateCurlZ(u, v) + zOffset;

                    verts.Add(new Vector3(x, y, z));
                    uvs.Add(side == 0 ? new Vector2(1f - u, v) : new Vector2(u, v));
                }
            }
        }

        // Front & back grid triangles
        for (int j = 0; j < SegY; j++)
        {
            for (int i = 0; i < SegX; i++)
            {
                int a = j * cols + i;
                int b = a + 1;
                int c = a + cols;
                int d = c + 1;

                // Front (+Z normal, clockwise when viewed from +Z): a(BL-from-back / BR-on-screen) -> b -> d, a -> d -> c
                tris.Add(a);
                tris.Add(b);
                tris.Add(d);
                tris.Add(a);
                tris.Add(d);
                tris.Add(c);

                // Back (-Z normal, reversed winding)
                int ab = a + gridCount;
                int bb = b + gridCount;
                int cb = c + gridCount;
                int db = d + gridCount;
                tris.Add(ab);
                tris.Add(db);
                tris.Add(bb);
                tris.Add(ab);
                tris.Add(cb);
                tris.Add(db);
            }
        }

        // Stitch outer edge rim so the sheet has clean physical thickness from all angles.
        // Bottom edge (j = 0, i = 0..SegX-1)
        for (int i = 0; i < SegX; i++)
            AddRimQuad(tris, i, i + 1, gridCount);
        // Right edge (+X: i = SegX, j = 0..SegY-1)
        for (int j = 0; j < SegY; j++)
            AddRimQuad(tris, j * cols + SegX, (j + 1) * cols + SegX, gridCount);
        // Top edge (j = SegY, i = SegX..1)
        for (int i = SegX; i > 0; i--)
            AddRimQuad(tris, SegY * cols + i, SegY * cols + (i - 1), gridCount);
        // Left edge (-X: i = 0, j = SegY..1)
        for (int j = SegY; j > 0; j--)
            AddRimQuad(tris, j * cols, (j - 1) * cols, gridCount);

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static float EvaluateCurlZ(float u, float v)
    {
        // Gentle ripple along width + bottom sheet lifting away from wall + corner dog-ear
        float arch = Mathf.Sin(u * Mathf.PI) * 0.0035f;
        float bottomCurl = Mathf.Pow(Mathf.Clamp01((0.36f - v) / 0.36f), 2f) * 0.015f;
        float cornerT = Mathf.Clamp01(((1f - u) + v - 1.55f) / 0.45f);
        float dogEar = cornerT * cornerT * 0.018f;
        float crease = Mathf.Sin((u * 1.4f + v * 0.8f) * Mathf.PI) * 0.0018f;
        return arch + bottomCurl + dogEar + crease;
    }

    private static void AddRimQuad(List<int> tris, int f0, int f1, int backOffset)
    {
        int b0 = f0 + backOffset;
        int b1 = f1 + backOffset;
        tris.Add(f0);
        tris.Add(b0);
        tris.Add(b1);
        tris.Add(f0);
        tris.Add(b1);
        tris.Add(f1);
    }
}
