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

        [Header("Debug")] 
        [SerializeField] private bool toggleDebug = true;
        [SerializeField] private float debugSphereRadius = 0.5f;
        [SerializeField] private bool toggleSliceView = false;
        [SerializeField, Range(0, 100)] private int slice = 0;
        [SerializeField] private bool switchDebugSphere = false;

        private int[,,] _densityGrid;
        public int[,,] Density => _densityGrid;

        public event Action DensityFilled;

        private int[,,] _densityGridBuffer;

        public Vector3Int Size => caveDimensions;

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
            _densityGridBuffer = new int[caveDimensions.x + 1, caveDimensions.y + 1, caveDimensions.z + 1];
            
            for (int i = 0; i < iterations; i++)
            {
                CaIteration(caveDimensions, _densityGrid, _densityGridBuffer, NeighborIndices, surviveThreshold,
                    birthThreshold);
                (_densityGrid, _densityGridBuffer) = (_densityGridBuffer, _densityGrid);
            }

            SealBorder(_densityGrid);
            KeepLargestAirRegion(caveDimensions, _densityGrid);

            DensityFilled?.Invoke();
        }

        private static int[,,] WhiteNoiseGrid(Vector3Int dimensions, float fillPercent)
        {
            int width = dimensions.x + 1;
            int height = dimensions.y + 1;
            int depth = dimensions.z + 1;

            var grid = new int[width, height, depth];

            for (int z = 0; z < depth; z++)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        if (Random.value < fillPercent)
                            grid[x, y, z] = 1;
                        else
                            grid[x, y, z] = 0;
                    }
                }
            }

            return grid;
        }

        private static void CaIteration(Vector3Int dimensions, int[,,] grid, int[,,] gridBuffer,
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
                        int amountAlive = 0;

                        foreach (var neighborIndex in neighborIndices)
                        {
                            Vector3Int neighbor = cellIndex + neighborIndex;

                            if (neighbor.x < 0 || neighbor.x >= width ||
                                neighbor.y < 0 || neighbor.y >= height ||
                                neighbor.z < 0 || neighbor.z >= depth ||
                                grid[neighbor.x, neighbor.y, neighbor.z] == 1)
                            {
                                amountAlive++;
                            }
                        }

                        if (grid[x, y, z] == 1)
                            gridBuffer[x, y, z] = amountAlive >= sThreshold ? 1 : 0;
                        else
                            gridBuffer[x, y, z] = amountAlive >= bThreshold ? 1 : 0;
                    }
                }
            }
        }

        private static int FloodFill(Vector3Int dimensions, int[,,] grid, Vector3Int start, int newValue)
        {
            int width = dimensions.x + 1;
            int height = dimensions.y + 1;
            int depth = dimensions.z + 1;

            int target = grid[start.x, start.y, start.z];
            if (target == newValue) return 0;

            var queue = new Queue<Vector3Int>();
            grid[start.x, start.y, start.z] = newValue;
            queue.Enqueue(start);
            int count = 1;

            while (queue.Count > 0)
            {
                Vector3Int cell = queue.Dequeue();

                foreach (var offset in AdjacentNeighbors)
                {
                    Vector3Int n = cell + offset;

                    if (n.x < 0 || n.x >= width ||
                        n.y < 0 || n.y >= height ||
                        n.z < 0 || n.z >= depth)
                        continue;

                    if (grid[n.x, n.y, n.z] != target)
                        continue;

                    grid[n.x, n.y, n.z] = newValue;
                    queue.Enqueue(n);
                    count++;
                }
            }

            return count;
        }

        private static void KeepLargestAirRegion(Vector3Int dimensions, int[,,] grid)
        {
            int width = dimensions.x + 1;
            int height = dimensions.y + 1;
            int depth = dimensions.z + 1;

            int nextLabel = 2;
            int largestLabel = -1;
            int largestSize = 0;

            for (int z = 0; z < depth; z++)
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (grid[x, y, z] != 0) continue;

                int size = FloodFill(dimensions, grid, new Vector3Int(x, y, z), nextLabel);
                if (size > largestSize)
                {
                    largestSize = size;
                    largestLabel = nextLabel;
                }

                nextLabel++;
            }

            for (int z = 0; z < depth; z++)
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (grid[x, y, z] >= 2)
                    grid[x, y, z] = grid[x, y, z] == largestLabel ? 0 : 1;
            }
        }

        private static void SealBorder(int[,,] grid)
        {
            int width = grid.GetLength(0);
            int height = grid.GetLength(1);
            int depth = grid.GetLength(2);

            for (int z = 0; z < depth; z++)
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (x == 0 || y == 0 || z == 0 ||
                    x == width - 1 || y == height - 1 || z == depth - 1)
                    grid[x, y, z] = 1;
            }
        }
        
        private void OnDrawGizmos()
        {
            if (toggleDebug) return;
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
                                if (_densityGrid[x, y, slice] == 0)
                                    Gizmos.DrawSphere(new Vector3(x, y, slice), debugSphereRadius);
                            }
                            else
                            {
                                if (_densityGrid[x, y, slice] == 1)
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
                                if (_densityGrid[x, y, z] == 0)
                                    Gizmos.DrawSphere(new Vector3(x, y, z), debugSphereRadius);
                            }
                            else
                            {
                                if (_densityGrid[x, y, z] == 1)
                                    Gizmos.DrawSphere(new Vector3(x, y, z), debugSphereRadius);
                            }
                        }
                    }
                }
            }
        }
    }
}