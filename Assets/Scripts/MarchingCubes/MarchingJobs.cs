using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace GraduationWorkDAE.MarchingCubes
{
    public sealed class MarchingTables : IDisposable
    {
        public NativeArray<int> EdgeTable;
        public NativeArray<int> TriTable;
        public NativeArray<int> VertexCount;
        public NativeArray<int3> CornerOffset;
        public NativeArray<int2> EdgePairs;

        public MarchingTables()
        {
            EdgeTable = new NativeArray<int>(MarchingLists.EdgeTable, Allocator.Persistent);

            TriTable = new NativeArray<int>(256 * 16, Allocator.Persistent);
            VertexCount = new NativeArray<int>(256, Allocator.Persistent);
            for (int cube = 0; cube < 256; cube++)
            {
                int count = 0;
                for (int k = 0; k < 16; k++)
                {
                    int value = MarchingLists.TriTable[cube, k];
                    TriTable[cube * 16 + k] = value;
                    if (value != -1) count++;
                }

                VertexCount[cube] = count;
            }

            CornerOffset = new NativeArray<int3>(MarchingLists.CornerOffset.Length, Allocator.Persistent);
            for (int i = 0; i < CornerOffset.Length; i++)
            {
                var c = MarchingLists.CornerOffset[i];
                CornerOffset[i] = new int3(c.x, c.y, c.z);
            }

            EdgePairs = new NativeArray<int2>(MarchingLists.EdgePairs.Length, Allocator.Persistent);
            for (int i = 0; i < EdgePairs.Length; i++)
            {
                var e = MarchingLists.EdgePairs[i];
                EdgePairs[i] = new int2(e.x, e.y);
            }
        }

        public void Dispose()
        {
            if (EdgeTable.IsCreated) EdgeTable.Dispose();
            if (TriTable.IsCreated) TriTable.Dispose();
            if (VertexCount.IsCreated) VertexCount.Dispose();
            if (CornerOffset.IsCreated) CornerOffset.Dispose();
            if (EdgePairs.IsCreated) EdgePairs.Dispose();
        }
    }

    internal static class MarchingJobHelpers
    {
        public const float IsoLevel = 0.5f;

        public static int Index(int3 dims, int3 p)
        {
            return p.x + p.y * dims.x + p.z * dims.x * dims.y;
        }

        public static int GetCubeIndex(NativeArray<int> grid, int3 dims, NativeArray<int3> cornerOffset, int3 cell)
        {
            int cubeIndex = 0;

            for (int i = 0; i < 8; i++)
            {
                int3 pos = cell + cornerOffset[i];
                if (grid[Index(dims, pos)] >= IsoLevel)
                    cubeIndex |= 1 << i;
            }

            return cubeIndex;
        }

        public static float3 Gradient(NativeArray<int> grid, int3 dims, int3 p)
        {
            int3 max = dims - 1;

            return new float3(
                grid[Index(dims, new int3(math.clamp(p.x + 1, 0, max.x), p.y, p.z))] -
                grid[Index(dims, new int3(math.clamp(p.x - 1, 0, max.x), p.y, p.z))],
                grid[Index(dims, new int3(p.x, math.clamp(p.y + 1, 0, max.y), p.z))] -
                grid[Index(dims, new int3(p.x, math.clamp(p.y - 1, 0, max.y), p.z))],
                grid[Index(dims, new int3(p.x, p.y, math.clamp(p.z + 1, 0, max.z)))] -
                grid[Index(dims, new int3(p.x, p.y, math.clamp(p.z - 1, 0, max.z)))]
            );
        }
    }

    [BurstCompile]
    public struct CountVerticesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int> density;
        [ReadOnly] public NativeArray<int3> chunkStarts;
        [ReadOnly] public NativeArray<int3> chunkEnds;
        [ReadOnly] public NativeArray<int3> cornerOffset;
        [ReadOnly] public NativeArray<int> vertexCountTable;
        public int3 dims;

        [WriteOnly] public NativeArray<int> counts;

        public void Execute(int chunk)
        {
            int3 start = chunkStarts[chunk];
            int3 end = chunkEnds[chunk];
            int total = 0;

            for (int x = start.x; x < end.x; x++)
            for (int y = start.y; y < end.y; y++)
            for (int z = start.z; z < end.z; z++)
            {
                int cubeIndex = MarchingJobHelpers.GetCubeIndex(density, dims, cornerOffset, new int3(x, y, z));
                total += vertexCountTable[cubeIndex];
            }

            counts[chunk] = total;
        }
    }
    
    [BurstCompile]
    public struct MarchingCubesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int> density;
        [ReadOnly] public NativeArray<int3> chunkStarts;
        [ReadOnly] public NativeArray<int3> chunkEnds;
        [ReadOnly] public NativeArray<int> offsets;

        [ReadOnly] public NativeArray<int> edgeTable;
        [ReadOnly] public NativeArray<int> triTable;
        [ReadOnly] public NativeArray<int3> cornerOffset;
        [ReadOnly] public NativeArray<int2> edgePairs;
        public int3 dims;

        [NativeDisableParallelForRestriction, WriteOnly]
        public NativeArray<float3> vertices;

        [NativeDisableParallelForRestriction, WriteOnly]
        public NativeArray<float3> normals;

        public void Execute(int chunk)
        {
            int3 start = chunkStarts[chunk];
            int3 end = chunkEnds[chunk];
            int write = offsets[chunk];

            var edgeVertices = new NativeArray<float3>(12, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var edgeNormals = new NativeArray<float3>(12, Allocator.Temp, NativeArrayOptions.UninitializedMemory);

            for (int x = start.x; x < end.x; x++)
            for (int y = start.y; y < end.y; y++)
            for (int z = start.z; z < end.z; z++)
            {
                int3 cell = new int3(x, y, z);
                int cubeIndex = MarchingJobHelpers.GetCubeIndex(density, dims, cornerOffset, cell);
                int edge = edgeTable[cubeIndex];
                if (edge == 0) continue;

                for (int i = 0; i < 12; i++)
                {
                    if ((edge & (1 << i)) == 0) continue;

                    int2 pair = edgePairs[i];
                    int3 p1 = cell + cornerOffset[pair.x];
                    int3 p2 = cell + cornerOffset[pair.y];

                    float d1 = density[MarchingJobHelpers.Index(dims, p1)] - MarchingJobHelpers.IsoLevel;
                    float d2 = density[MarchingJobHelpers.Index(dims, p2)] - MarchingJobHelpers.IsoLevel;
                    float fraction = d1 / (d1 - d2);

                    float3 g1 = MarchingJobHelpers.Gradient(density, dims, p1);
                    float3 g2 = MarchingJobHelpers.Gradient(density, dims, p2);

                    edgeVertices[i] = math.lerp((float3)p1, (float3)p2, fraction);
                    edgeNormals[i] = -math.normalizesafe(math.lerp(g1, g2, fraction));
                }

                int row = cubeIndex * 16;
                for (int t = 0; t < 15; t += 3)
                {
                    int a = triTable[row + t];
                    if (a == -1) break;
                    int b = triTable[row + t + 1];
                    int c = triTable[row + t + 2];

                    vertices[write] = edgeVertices[c];
                    normals[write] = edgeNormals[c];
                    write++;

                    vertices[write] = edgeVertices[b];
                    normals[write] = edgeNormals[b];
                    write++;

                    vertices[write] = edgeVertices[a];
                    normals[write] = edgeNormals[a];
                    write++;
                }
            }
        }
    }
}