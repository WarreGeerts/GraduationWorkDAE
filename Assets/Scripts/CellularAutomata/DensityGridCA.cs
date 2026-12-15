using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GraduationWorkDAE.CellularAutomata
{
    public class DensityGridCA : MonoBehaviour
    {
        [Header("White Noise")] [SerializeField, Range(0, 1)]
        private float fillPercentage = 0.55f;

        [SerializeField] private Vector3Int caveDimensions = new Vector3Int(20, 20, 20);
        [SerializeField] private int seed = 25;

        [Header("Cellular Automata")]
        [SerializeField, Range(0, 26), Tooltip("Solid cells stay solid with at least this many solid neighbors")]
        private int surviveThreshold = 13;

        [SerializeField, Range(0, 27),
         Tooltip("Air cells become solid with at least this many solid neighbors (27 = never)")]
        private int birthThreshold = 13;

        [SerializeField, Range(1, 10)] private int iterations = 5;

        [Header("Debug")] [SerializeField] private float debugSphereRadius = 0.5f;
        [SerializeField] private bool toggleSliceView = false;
        [SerializeField, Range(0, 100)] private int slice = 0;
        [SerializeField] private bool switchDebugSphere = false;

        private int[] _densityGrid;
        private int[] _densityGridBuffer;

        private static readonly Vector3Int[] NeighborIndices =
        {
            //front
            new Vector3Int(-1, 1, 1),
            new Vector3Int(0, 1, 1),
            new Vector3Int(1, 1, 1),

            new Vector3Int(-1, 0, 1),
            new Vector3Int(0, 0, 1),
            new Vector3Int(1, 0, 1),

            new Vector3Int(-1, -1, 1),
            new Vector3Int(0, -1, 1),
            new Vector3Int(1, -1, 1),

            //middle
            new Vector3Int(-1, 1, 0),
            new Vector3Int(0, 1, 0),
            new Vector3Int(1, 1, 0),

            new Vector3Int(-1, 0, 0),
            new Vector3Int(1, 0, 0),

            new Vector3Int(-1, -1, 0),
            new Vector3Int(0, -1, 0),
            new Vector3Int(1, -1, 0),

            //back
            new Vector3Int(-1, 1, -1),
            new Vector3Int(0, 1, -1),
            new Vector3Int(1, 1, -1),

            new Vector3Int(-1, 0, -1),
            new Vector3Int(0, 0, -1),
            new Vector3Int(1, 0, -1),

            new Vector3Int(-1, -1, -1),
            new Vector3Int(0, -1, -1),
            new Vector3Int(1, -1, -1)
        };

        private static readonly Vector3Int[] AdjacentNeighbors =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
            new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1)
        };

        private void Start()
        {
            Random.InitState(seed);
            _densityGrid = WhiteNoiseGrid(caveDimensions, fillPercentage);
            _densityGridBuffer = new int[_densityGrid.Length];

            for (int i = 0; i < iterations; i++)
            {
                CaIteration(caveDimensions, _densityGrid, _densityGridBuffer, NeighborIndices,surviveThreshold,birthThreshold);
                (_densityGrid, _densityGridBuffer) = (_densityGridBuffer, _densityGrid);
            }

            KeepLargestAirRegion(caveDimensions, _densityGrid);
        }

        private static int[] WhiteNoiseGrid(Vector3Int dimensions, float fillPercent)
        {
            int width = dimensions.x + 1;
            int height = dimensions.y + 1;
            int depth = dimensions.z + 1;

            var grid = new int[width * height * depth];

            for (int z = 0; z < depth; z++)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int gridIndex = x + y * width + z * width * height;

                        if (Random.value < fillPercent)
                            grid[gridIndex] = 1;
                        else
                            grid[gridIndex] = 0;
                    }
                }
            }

            return grid;
        }

        private static void CaIteration(Vector3Int dimensions, int[] grid, int[] gridBuffer, 
            Vector3Int[] neighborIndices, int sThreshold, int bThreshold)
        {
            int width = dimensions.x + 1;
            int height = dimensions.y + 1;
            int depth = dimensions.z + 1;

            for (int z = 0; z < depth; z++)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        Vector3Int cellIndex = new Vector3Int(x, y, z);
                        int gridIndex = x + y * width + z * width * height;
                        int amountAlive = 0;

                        foreach (var neighborIndex in neighborIndices)
                        {
                            Vector3Int neighbor = cellIndex + neighborIndex;

                            int neighborGridIndex = (neighbor.x) +
                                                    (neighbor.y) * width +
                                                    (neighbor.z) * width * height;

                            if (neighbor.x < 0 || neighbor.x >= width ||
                                neighbor.y < 0 || neighbor.y >= height ||
                                neighbor.z < 0 || neighbor.z >= depth ||
                                grid[neighborGridIndex] == 1)
                            {
                                amountAlive++;
                            }
                        }

                        if (grid[gridIndex] == 1)
                            gridBuffer[gridIndex] = amountAlive >= sThreshold ? 1 : 0;
                        else
                            gridBuffer[gridIndex] = amountAlive >= bThreshold ? 1 : 0;
                    }
                }
            }
        }

        private static int FloodFill(Vector3Int dimensions, int[] grid, int startIndex, int newValue)
        {
            int width = dimensions.x + 1;
            int height = dimensions.y + 1;
            int depth = dimensions.z + 1;

            int target = grid[startIndex];
            if (target == newValue) return 0;

            var queue = new Queue<int>();
            grid[startIndex] = newValue;
            queue.Enqueue(startIndex);
            int count = 1;

            while (queue.Count > 0)
            {
                int index = queue.Dequeue();

                int x = index % width;
                int y = (index / width) % height;
                int z = index / (width * height);

                foreach (var d in AdjacentNeighbors)
                {
                    int nx = x + d.x;
                    int ny = y + d.y;
                    int nz = z + d.z;

                    if ((uint)nx >= (uint)width || (uint)ny >= (uint)height || (uint)nz >= (uint)depth)
                        continue;

                    int neighborIndex = nx + ny * width + nz * width * height;

                    if (grid[neighborIndex] == target)
                    {
                        grid[neighborIndex] = newValue;
                        queue.Enqueue(neighborIndex);
                        count++;
                    }
                }
            }

            return count;
        }

        private static void KeepLargestAirRegion(Vector3Int dimensions, int[] grid)
        {
            int nextLabel = 2;
            int largestLabel = -1;
            int largestSize = 0;

            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i] != 0) continue;

                int size = FloodFill(dimensions, grid, i, nextLabel);
                if (size > largestSize)
                {
                    largestSize = size;
                    largestLabel = nextLabel;
                }

                nextLabel++;
            }

            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i] >= 2)
                    grid[i] = (grid[i] == largestLabel) ? 0 : 1;
            }
        }

        private void OnDrawGizmos()
        {
            if (_densityGrid == null || _densityGrid.Length == 0) return;

            int width = caveDimensions.x + 1;
            int height = caveDimensions.y + 1;
            int depth = caveDimensions.z + 1;

            if (toggleSliceView)
            {
                if (slice < depth)
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            if (switchDebugSphere)
                            {
                                if (_densityGrid[x + y * width + slice * width * height] == 0)
                                    Gizmos.DrawSphere(new Vector3(x, y, slice), debugSphereRadius);
                            }
                            else
                            {
                                if (_densityGrid[x + y * width + slice * width * height] == 1)
                                    Gizmos.DrawSphere(new Vector3(x, y, slice), debugSphereRadius);
                            }
                        }
                    }
            }
            else
            {
                for (int z = 0; z < depth; z++)
                {
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            if (switchDebugSphere)
                            {
                                if (_densityGrid[x + y * width + z * width * height] == 0)
                                    Gizmos.DrawSphere(new Vector3(x, y, z), debugSphereRadius);
                            }
                            else
                            {
                                if (_densityGrid[x + y * width + z * width * height] == 1)
                                    Gizmos.DrawSphere(new Vector3(x, y, z), debugSphereRadius);
                            }
                        }
                    }
                }
            }
        }
    }
}