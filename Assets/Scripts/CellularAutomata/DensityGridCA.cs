using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace GraduationWorkDAE.CellularAutomata
{
    public class DensityGridCA : MonoBehaviour
    {
        private const int BatchSize = 64; // tune this when you benchmark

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

        [Header("Performance")]
        [SerializeField, Tooltip("On: Burst-compiled jobs. Off: plain C# on the main thread (baseline).")]
        private bool useBurstJobs = true;

        [SerializeField, Tooltip("Log how long generation took, and how many solid cells the result has.")]
        private bool logTiming = true;

        [Header("Debug")] [SerializeField] private bool toggleDebug = true;
        [SerializeField] private float debugSphereRadius = 0.5f;
        [SerializeField] private bool toggleSliceView = false;
        [SerializeField, Range(0, 100)] private int slice = 0;
        [SerializeField] private bool switchDebugSphere = false;

        // Flat grid: index = x + y * width + z * width * height, with width/height/depth = dimensions + 1
        private NativeArray<int> _density;
        public NativeArray<int> Density => _density;
        public Vector3Int Size => caveDimensions;

        public event Action DensityFilled;

        public int Index(int x, int y, int z) =>
            x + y * (caveDimensions.x + 1) + z * (caveDimensions.x + 1) * (caveDimensions.y + 1);

        public int Get(int x, int y, int z) => _density[Index(x, y, z)];

        private void Start()
        {
            Generate();
        }

        // Change "Use Burst Jobs" in the Inspector during Play mode, then run this from the component's context menu
        [ContextMenu("Regenerate")]
        public void Generate()
        {
            DisposeGrid();

            var size = new int3(caveDimensions.x + 1, caveDimensions.y + 1, caveDimensions.z + 1);
            int length = size.x * size.y * size.z;

            double computeMs;
            _density = useBurstJobs
                ? GenerateWithJobs(size, length, out computeMs)
                : GenerateManaged(size, length, out computeMs);

            if (logTiming)
            {
                int solid = 0;
                for (int i = 0; i < _density.Length; i++)
                    if (_density[i] == 1)
                        solid++;

                Debug.Log($"[DensityGridCA] {(useBurstJobs ? "Burst jobs" : "Managed")}: {computeMs:F2} ms " +
                          $"({size.x}x{size.y}x{size.z} points, {iterations} iterations, {solid} solid cells)");
            }

            DensityFilled?.Invoke();
        }

        private NativeArray<int> GenerateWithJobs(int3 size, int length, out double computeMs)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();

            // Two buffers for ping-pong. Every element gets written before it's read, so no need to clear them.
            var a = new NativeArray<int>(length, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            var b = new NativeArray<int>(length, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);

            // Chain the jobs with dependencies, then complete once at the end.
            JobHandle handle = new WhiteNoiseJob
            {
                seed = (uint)seed,
                fillPercent = fillPercentage,
                grid = a
            }.Schedule(length, BatchSize);

            for (int i = 0; i < iterations; i++)
            {
                handle = new CaIterationJob
                {
                    input = a,
                    output = b,
                    size = size,
                    surviveThreshold = surviveThreshold,
                    birthThreshold = birthThreshold
                }.Schedule(length, BatchSize, handle);

                (a, b) = (b, a); // the result of this step is now in `a`
            }

            handle = new SealBorderJob { grid = a, size = size }.Schedule(length, BatchSize, handle);
            handle = new KeepLargestAirRegionJob { grid = a, size = size }.Schedule(handle);

            handle.Complete();

            timer.Stop();
            computeMs = timer.Elapsed.TotalMilliseconds;

            b.Dispose();
            return a;
        }

        private NativeArray<int> GenerateManaged(int3 size, int length, out double computeMs)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();

            var a = new int[length];
            var b = new int[length];

            DensityManaged.WhiteNoise(a, (uint)seed, fillPercentage);

            for (int i = 0; i < iterations; i++)
            {
                DensityManaged.CaIteration(a, b, size, surviveThreshold, birthThreshold);
                (a, b) = (b, a); // the result of this step is now in `a`
            }

            DensityManaged.SealBorder(a, size);
            DensityManaged.KeepLargestAirRegion(a, size);

            timer.Stop();
            computeMs = timer.Elapsed.TotalMilliseconds;

            // Copy into the NativeArray so the rest of the project (marching cubes, gizmos) doesn't care
            // which path ran. This copy is not part of the measured time.
            var result = new NativeArray<int>(length, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            result.CopyFrom(a);
            return result;
        }

        private void DisposeGrid()
        {
            if (_density.IsCreated) _density.Dispose();
        }

        private void OnDestroy()
        {
            DisposeGrid();
        }

        private void OnDrawGizmos()
        {
            if (toggleDebug) return;
            if (!_density.IsCreated) return;

            int width = caveDimensions.x + 1;
            int height = caveDimensions.y + 1;
            int depth = caveDimensions.z + 1;

            // grid was built with other dimensions (changed in the Inspector during Play mode)
            if (_density.Length != width * height * depth) return;

            int wanted = switchDebugSphere ? 0 : 1;

            if (toggleSliceView)
            {
                if (slice >= depth) return;

                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (_density[x + y * width + slice * width * height] == wanted)
                        Gizmos.DrawSphere(new Vector3(x, y, slice), debugSphereRadius);
                }
            }
            else
            {
                for (int z = 0; z < depth; z++)
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (_density[x + y * width + z * width * height] == wanted)
                        Gizmos.DrawSphere(new Vector3(x, y, z), debugSphereRadius);
                }
            }
        }
    }
}
