using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Scripting;

namespace GraduationWorkDAE.MarchingCubes
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class MarchingCubes : MonoBehaviour
    {
        static readonly ProfilerMarker SMeshCreationPerfMarker = new ProfilerMarker("MarchingCubes.CreateMesh");

        [SerializeField, RequiredMember] private MeshFilter meshFilter;
        [SerializeField, RequiredMember] private MeshCollider meshCollider;

        private const float IsoLevel = 0.5f;
        
        public void Build(NativeArray<int> density, Vector3Int size, Vector3Int start, Vector3Int end)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();

            Vector3Int dims = size + Vector3Int.one;

            for (int x = start.x; x < end.x; x++)
            for (int y = start.y; y < end.y; y++)
            for (int z = start.z; z < end.z; z++)
            {
                var cell = new Vector3Int(x, y, z);
                int cubeIndex = GetCubeIndex(density, dims, cell);
                Vector3[] edges = GetCutEdges(density, dims, cell, cubeIndex, out var edgeNormals);
                FillLists(edges, cubeIndex, edgeNormals, ref vertices, ref indices, ref normals);
            }

            if (vertices.Count > 0)
                CreateMesh(vertices, indices, normals, ref meshFilter, ref meshCollider);
        }
        
        public void ApplyMesh(NativeArray<float3> vertices, NativeArray<float3> normals, NativeArray<int> indices,
            int start, int count)
        {
            var mesh = new Mesh();

            if (count > 65535)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            mesh.SetVertices(vertices, start, count);
            mesh.SetNormals(normals, start, count);
            mesh.SetIndices(indices, 0, count, MeshTopology.Triangles, 0);

            meshFilter.mesh = mesh;
            meshCollider.sharedMesh = mesh;
        }

        private void OnDestroy()
        {
            if (meshFilter != null && meshFilter.sharedMesh != null)
                Destroy(meshFilter.sharedMesh);
        }

        private static int Index(Vector3Int dims, int x, int y, int z)
        {
            return x + y * dims.x + z * dims.x * dims.y;
        }

        private static int GetCubeIndex(NativeArray<int> grid, Vector3Int dims, Vector3Int point)
        {
            int cubeIndex = 0;

            // loop over 8 bits (every "i" represents a bit inside an 8-bit number)
            for (int i = 0; i < 8; i++)
            {
                // corner position is the point position + the offset away from the main corner
                Vector3Int pos = point + MarchingLists.CornerOffset[i];

                // gets the density value of the position inside the grid
                float density = grid[Index(dims, pos.x, pos.y, pos.z)];

                // if the density is bigger than or equal to the iso level bit shift 1 into the position given by "i"
                if (density >= IsoLevel)
                {
                    cubeIndex |= 1 << i;
                }
            }

            // return the cubeIndex
            return cubeIndex;
        }

        private static Vector3[] GetCutEdges(NativeArray<int> grid, Vector3Int dims, Vector3Int cell, int cubeIndex,
            out Vector3[] normals)
        {
            // An edge is only cut when one end is solid (positive) and the other is empty

            Vector3[] vertexPositions = new Vector3[12];
            normals = new Vector3[12];

            // get the edge outside the edgeTable using the cubeIndex
            int edge = MarchingLists.EdgeTable[cubeIndex];

            // loop over the 12 edges possible inside a cube
            for (int i = 0; i < 12; i++)
            {
                // if the edge's bit on position "i" is not 0
                if ((edge & (1 << i)) != 0)
                {
                    // get the corner pair of the current edge
                    Vector2Int edgePair = MarchingLists.EdgePairs[i];

                    // get the point position inside the grid
                    Vector3Int p1 = cell + MarchingLists.CornerOffset[edgePair.x];
                    Vector3Int p2 = cell + MarchingLists.CornerOffset[edgePair.y];

                    // get the density of both points
                    float d1 = grid[Index(dims, p1.x, p1.y, p1.z)] - IsoLevel;
                    float d2 = grid[Index(dims, p2.x, p2.y, p2.z)] - IsoLevel;

                    // get the fraction of both densities for interpolation
                    // one of these is always negative and the other positive, resulting in a fraction
                    // if the fraction is lower than 50% it's closer to p1, higher is closer to p2
                    // (e.g. d1 = 2, d2 = -3, 2 / (2 - (-3)) = 2 / 5 = 40% -> closer to p1)
                    float fraction = d1 / (d1 - d2);

                    // get gradient of the point
                    Vector3 g1 = GradientAtOnePoint(grid, dims, p1);
                    Vector3 g2 = GradientAtOnePoint(grid, dims, p2);

                    // interpolate the point using Lerp, and put it inside the vertexPosition "i"
                    vertexPositions[i] = Vector3.Lerp(p1, p2, fraction);
                    normals[i] = Vector3.Lerp(g1, g2, fraction);
                    normals[i] = -normals[i].normalized;
                }
            }

            // return the vertexPositions
            return vertexPositions;
        }

        private static void FillLists(Vector3[] vertexPositions, int cubeIndex, Vector3[] normals,
            ref List<Vector3> meshVertices, ref List<int> meshIndices, ref List<Vector3> meshNormals)
        {
            int[] value = { 0, 0, 0 };
            int cornerIndex = 0;

            // while the 1ste value of the triangle isn't equal to -1, do:
            while (value[0] != -1)
            {
                // get the value out the triangle table of the current cubeIndex and corner cornerIndex
                value[0] = MarchingLists.TriTable[cubeIndex, cornerIndex];
                if (value[0] == -1) break; // break outside the while when -1 is found
                value[1] = MarchingLists.TriTable[cubeIndex, cornerIndex + 1];
                value[2] = MarchingLists.TriTable[cubeIndex, cornerIndex + 2];

                // fill the meshVertices and Indices with the vertexPositions using value to say what goes where
                // order goes from 2 -> 0 due to winding issue
                meshVertices.Add(vertexPositions[value[2]]);
                meshNormals.Add(normals[value[2]]);
                meshIndices.Add(meshVertices.Count - 1);

                meshVertices.Add(vertexPositions[value[1]]);
                meshNormals.Add(normals[value[1]]);
                meshIndices.Add(meshVertices.Count - 1);

                meshVertices.Add(vertexPositions[value[0]]);
                meshNormals.Add(normals[value[0]]);
                meshIndices.Add(meshVertices.Count - 1);

                // increment cornerIndex by 3 for the next triangle
                cornerIndex += 3;
            }
        }

        private static void CreateMesh(List<Vector3> meshVertices, List<int> meshIndices, List<Vector3> meshNormals,
            ref MeshFilter mF, ref MeshCollider mC)
        {
            // create a new Mesh object with indexFormat 32, vertices equal to meshVertices and triangles equal to meshIndices
            Mesh mesh = new Mesh
            {
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
                vertices = meshVertices.ToArray(),
                triangles = meshIndices.ToArray(),
                normals = meshNormals.ToArray(),
            };

            // recalculate both Bounds of the mesh
            mesh.RecalculateBounds();

            // put the new mesh into the meshFilter.mesh
            mF.mesh = mesh;
            mC.sharedMesh = mesh;
        }

        private static Vector3 GradientAtOnePoint(NativeArray<int> grid, Vector3Int dims, Vector3Int p)
        {
            int xMax = dims.x - 1;
            int yMax = dims.y - 1;
            int zMax = dims.z - 1;

            return new Vector3(
                grid[Index(dims, Mathf.Clamp(p.x + 1, 0, xMax), p.y, p.z)] -
                grid[Index(dims, Mathf.Clamp(p.x - 1, 0, xMax), p.y, p.z)],
                grid[Index(dims, p.x, Mathf.Clamp(p.y + 1, 0, yMax), p.z)] -
                grid[Index(dims, p.x, Mathf.Clamp(p.y - 1, 0, yMax), p.z)],
                grid[Index(dims, p.x, p.y, Mathf.Clamp(p.z + 1, 0, zMax))] -
                grid[Index(dims, p.x, p.y, Mathf.Clamp(p.z - 1, 0, zMax))]
            );
        }
    }
}
