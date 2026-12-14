using System.Numerics;
using RayQueryLab.Graphics;

namespace RayQueryLab.Geometry;

public static class TerrainMesh
{
    public static (Vertex[] Vertices, uint[] Indices) Create(float size, int subdivisions)
    {
        if (!float.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (subdivisions < 1 || subdivisions > 2048) throw new ArgumentOutOfRangeException(nameof(subdivisions));

        int side = subdivisions + 1;
        float step = size / subdivisions;
        float halfSize = size * 0.5f;

        Vertex[] vertices = new Vertex[side * side];
        uint[] indices = new uint[subdivisions * subdivisions * 6];

        Vector3 color = new(0.85f, 0.91f, 0.96f);

        for (int z = 0; z < side; z++)
        {
            for (int x = 0; x < side; x++)
            {
                Vector3 position = new(x * step - halfSize, 0, z * step - halfSize);
                vertices[z * side + x] = new Vertex(position, color);
            }
        }

        int index = 0;

        for (int z = 0; z < subdivisions; z++)
        {
            for (int x = 0; x < subdivisions; x++)
            {
                uint a = (uint)(z * side + x);
                uint b = a + 1;
                uint d = a + (uint)side;
                uint c = d + 1;

                indices[index++] = a;
                indices[index++] = c;
                indices[index++] = b;

                indices[index++] = a;
                indices[index++] = d;
                indices[index++] = c;
            }
        }

        return (vertices, indices);
    }
}