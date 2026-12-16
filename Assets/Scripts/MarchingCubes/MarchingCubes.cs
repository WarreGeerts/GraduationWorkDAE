using System.Collections.Generic;
using GraduationWorkDAE.CellularAutomata;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Scripting;

namespace GraduationWorkDAE.MarchingCubes
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class MarchingCubes : MonoBehaviour
    {
        static readonly ProfilerMarker SMeshCreationPerfMarker = new ProfilerMarker("MarchingCubes.CreateMesh");

        //[SerializeField, RequiredMember] private DensityGridCA densityGrid;
        [SerializeField, RequiredMember] private MeshFilter meshFilter;
        [SerializeField, RequiredMember] private MeshCollider meshCollider;

        private const float IsoLevel = 0.5f;

        /*private void OnEnable()
        {
            densityGrid.DensityFilled += OnDensityFilled;
        }

        private void OnDisable()
        {
            densityGrid.DensityFilled -= OnDensityFilled;
        }

        private void OnDensityFilled()
        {
            SMeshCreationPerfMarker.Begin();

            if (densityGrid.Density == null) return;
            int[,,] dGrid = densityGrid.Density;
            int pad = 0;

            List<Vector3> meshVertices = new List<Vector3>();
            List<Vector3> meshNormals = new List<Vector3>();
            List<int> meshIndices = new List<int>();

            Vector3Int caveSize = densityGrid.Size;

            // loop over every single point
            for (int x = 0; x < caveSize.x; x++)
            {
                for (int y = 0; y < caveSize.y; y++)
                {
                    for (int z = 0; z < caveSize.z; z++)
                    {
                        // get cube index of cube
                        int cubeIndex = GetCubeIndex(dGrid, pad, new Vector3Int(x, y, z));

                        // get cut edges
                        Vector3[] vertexPositions = GetCutEdges(dGrid, pad, new Vector3Int(x, y, z), cubeIndex,
                            out var normals);

                        // fill mesh Vertex- and IndexList
                        FillLists(vertexPositions, cubeIndex, normals, ref meshVertices, ref meshIndices,
                            ref meshNormals);
                    }
                }
            }

            // create mesh and assign
            CreateMesh(meshVertices, meshIndices, meshNormals, ref meshFilter, ref meshCollider);

            SMeshCreationPerfMarker.End();
        }
        */
        
        public void Build(int[,,] grid, Vector3Int start, Vector3Int end)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();

            for (int x = start.x; x < end.x; x++)
            for (int y = start.y; y < end.y; y++)
            for (int z = start.z; z < end.z; z++)
            {
                var cell = new Vector3Int(x, y, z);
                int cubeIndex = GetCubeIndex(grid, 0, cell);
                Vector3[] edges = GetCutEdges(grid, 0, cell, cubeIndex, out var edgeNormals);
                FillLists(edges, cubeIndex, edgeNormals, ref vertices, ref indices, ref normals);
            }

            if (vertices.Count > 0)
                CreateMesh(vertices, indices, normals, ref meshFilter, ref meshCollider);
        }

        private static int GetCubeIndex(int[,,] grid, int pad, Vector3Int point)
        {
            int cubeIndex = 0;

            // loop over 8 bits (every "i" represents a bit inside an 8-bit number)
            for (int i = 0; i < 8; i++)
            {
                // corner position is the point position + the offset away from the main corner
                Vector3Int pos = point + MarchingLists.CornerOffset[i];

                // gets the density value of the position inside the grid
                float density = grid[pos.x + pad, pos.y + pad, pos.z + pad];

                // if the density is bigger than or equal to 0 bit shift 1 into the position given by "i"
                if (density >= IsoLevel)
                {
                    cubeIndex |= 1 << i;
                }
            }

            // return the cubeIndex
            return cubeIndex;
        }

        private static Vector3[] GetCutEdges(int[,,] grid, int pad, Vector3Int cell, int cubeIndex,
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

                    // get the point position outside the grid
                    Vector3Int p1 = cell + MarchingLists.CornerOffset[edgePair.x];
                    Vector3Int p2 = cell + MarchingLists.CornerOffset[edgePair.y];

                    Vector3Int p1Pad = cell + MarchingLists.CornerOffset[edgePair.x] + Vector3Int.one * pad;
                    Vector3Int p2Pad = cell + MarchingLists.CornerOffset[edgePair.y] + Vector3Int.one * pad;

                    // get the density of both points
                    float d1 = grid[p1Pad.x, p1Pad.y, p1Pad.z] - IsoLevel;
                    float d2 = grid[p2Pad.x, p2Pad.y, p2Pad.z] - IsoLevel;

                    // get the fraction of both densities for interpolation
                    // one of these is always negative and the other positive, resulting in a fraction
                    // if the fraction is lower than 50% it's closer to p1, higher is closer to p2
                    // (e.g. d1 = 2, d2 = -3, 2 / (2 - (-3)) = 2 / 5 = 40% -> closer to p1)
                    float fraction = d1 / (d1 - d2);

                    // get gradient of the point
                    Vector3 g1 = GradientAtOnePoint(grid, p1Pad);
                    Vector3 g2 = GradientAtOnePoint(grid, p2Pad);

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

        private static Vector3 GradientAtOnePoint(int[,,] grid, Vector3Int point)
        {
            return new Vector3(
                grid[Mathf.Clamp(point.x + 1, 0, grid.GetLength(0) - 1), point.y, point.z] -
                grid[Mathf.Clamp(point.x - 1, 0, grid.GetLength(0) - 1), point.y, point.z],
                grid[point.x, Mathf.Clamp(point.y + 1, 0, grid.GetLength(1) - 1), point.z] -
                grid[point.x, Mathf.Clamp(point.y - 1, 0, grid.GetLength(1) - 1), point.z],
                grid[point.x, point.y, Mathf.Clamp(point.z + 1, 0, grid.GetLength(2) - 1)] -
                grid[point.x, point.y, Mathf.Clamp(point.z - 1, 0, grid.GetLength(2) - 1)]
            );
        }
    }
}