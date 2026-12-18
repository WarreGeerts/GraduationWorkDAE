using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace GraduationWorkDAE.CellularAutomata
{
    [BurstCompile]
    public struct WhiteNoiseJob : IJobParallelFor
    {
        public uint seed;
        public float fillPercent;
        [WriteOnly] public NativeArray<int> grid;

        public void Execute(int index)
        {
            var rng = Random.CreateFromIndex((uint)index ^ (seed * 0x9E3779B9u));
            grid[index] = rng.NextFloat() < fillPercent ? 1 : 0;
        }
    }

    [BurstCompile]
    public struct CaIterationJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int> input;
        [WriteOnly] public NativeArray<int> output;
        public int3 size;
        public int surviveThreshold;
        public int birthThreshold;

        public void Execute(int index)
        {
            int layer = size.x * size.y;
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

    [BurstCompile]
    public struct SealBorderJob : IJobParallelFor
    {
        public NativeArray<int> grid;
        public int3 size;

        public void Execute(int index)
        {
            int x = index % size.x;
            int y = (index / size.x) % size.y;
            int z = index / (size.x * size.y);

            if (x == 0 || y == 0 || z == 0 ||
                x == size.x - 1 || y == size.y - 1 || z == size.z - 1)
                grid[index] = 1;
        }
    }

    [BurstCompile]
    public struct KeepLargestAirRegionJob : IJob
    {
        public NativeArray<int> grid;
        public int3 size;

        public void Execute()
        {
            var stack = new NativeArray<int>(grid.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);

            int nextLabel = 2;
            int largestLabel = -1;
            int largestSize = 0;

            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i] != 0) continue;

                int regionSize = FloodFill(i, nextLabel, stack);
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

            stack.Dispose();
        }

        private int FloodFill(int start, int label, NativeArray<int> stack)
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

                if (x > 0) Push(i - 1, label, stack, ref top);
                if (x < w - 1) Push(i + 1, label, stack, ref top);
                if (y > 0) Push(i - w, label, stack, ref top);
                if (y < size.y - 1) Push(i + w, label, stack, ref top);
                if (z > 0) Push(i - layer, label, stack, ref top);
                if (z < size.z - 1) Push(i + layer, label, stack, ref top);
            }

            return count;
        }

        private void Push(int index, int label, NativeArray<int> stack, ref int top)
        {
            if (grid[index] != 0) return;
            grid[index] = label;
            stack[top++] = index;
        }
    }
}