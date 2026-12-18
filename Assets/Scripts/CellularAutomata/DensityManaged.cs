using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace GraduationWorkDAE.CellularAutomata
{
    public static class DensityManaged
    {
        public static void WhiteNoise(int[] grid, uint seed, float fillPercent)
        {
            for (int i = 0; i < grid.Length; i++)
            {
                var rng = Random.CreateFromIndex((uint)i ^ (seed * 0x9E3779B9u));
                grid[i] = rng.NextFloat() < fillPercent ? 1 : 0;
            }
        }

        public static void CaIteration(int[] input, int[] output, int3 size, int surviveThreshold, int birthThreshold)
        {
            int layer = size.x * size.y;

            for (int index = 0; index < input.Length; index++)
            {
                int x = index % size.x;
                int y = (index / size.x) % size.y;
                int z = index / layer;

                int alive = 0;
                for (int dz = -1; dz <= 1; dz++)
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;

                    int nx = x + dx;
                    int ny = y + dy;
                    int nz = z + dz;

                    // outside the grid counts as solid
                    if (nx < 0 || nx >= size.x ||
                        ny < 0 || ny >= size.y ||
                        nz < 0 || nz >= size.z ||
                        input[nx + ny * size.x + nz * layer] == 1)
                    {
                        alive++;
                    }
                }

                if (input[index] == 1)
                    output[index] = alive >= surviveThreshold ? 1 : 0;
                else
                    output[index] = alive >= birthThreshold ? 1 : 0;
            }
        }

        public static void SealBorder(int[] grid, int3 size)
        {
            for (int index = 0; index < grid.Length; index++)
            {
                int x = index % size.x;
                int y = (index / size.x) % size.y;
                int z = index / (size.x * size.y);

                if (x == 0 || y == 0 || z == 0 ||
                    x == size.x - 1 || y == size.y - 1 || z == size.z - 1)
                    grid[index] = 1;
            }
        }

        public static void KeepLargestAirRegion(int[] grid, int3 size)
        {
            var stack = new int[grid.Length]; // every cell is pushed at most once

            int nextLabel = 2; // 0 = air, 1 = solid, 2+ = labelled air region
            int largestLabel = -1;
            int largestSize = 0;

            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i] != 0) continue;

                int regionSize = FloodFill(grid, size, i, nextLabel, stack);
                if (regionSize > largestSize)
                {
                    largestSize = regionSize;
                    largestLabel = nextLabel;
                }

                nextLabel++;
            }

            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i] >= 2)
                    grid[i] = grid[i] == largestLabel ? 0 : 1;
            }
        }

        private static int FloodFill(int[] grid, int3 size, int start, int label, int[] stack)
        {
            int w = size.x;
            int layer = size.x * size.y;
            int count = 0;

            int top = 0;
            grid[start] = label;
            stack[top++] = start;

            while (top > 0)
            {
                int i = stack[--top];
                count++;

                int x = i % w;
                int y = (i / w) % size.y;
                int z = i / layer;

                if (x > 0) Push(grid, i - 1, label, stack, ref top);
                if (x < w - 1) Push(grid, i + 1, label, stack, ref top);
                if (y > 0) Push(grid, i - w, label, stack, ref top);
                if (y < size.y - 1) Push(grid, i + w, label, stack, ref top);
                if (z > 0) Push(grid, i - layer, label, stack, ref top);
                if (z < size.z - 1) Push(grid, i + layer, label, stack, ref top);
            }

            return count;
        }

        private static void Push(int[] grid, int index, int label, int[] stack, ref int top)
        {
            if (grid[index] != 0) return;
            grid[index] = label;
            stack[top++] = index;
        }
    }
}
