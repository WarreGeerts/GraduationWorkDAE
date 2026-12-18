using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using GraduationWorkDAE.CellularAutomata;

namespace GraduationWorkDAE.MarchingCubes
{
    public class CaveChunkManager : MonoBehaviour
    {
        [SerializeField] private DensityGridCA densityGrid;
        [SerializeField] private MarchingCubes chunkPrefab;
        [SerializeField, Min(1)] private int chunkSize = 16;

        [Header("Performance")]
        [SerializeField, Tooltip("On: Burst jobs build all chunk meshes. Off: the original managed Build per chunk.")]
        private bool useBurstJobs = true;

        [SerializeField] private bool logTiming = true;

        private MarchingTables _tables;

        private void OnEnable() => densityGrid.DensityFilled += BuildChunks;
        private void OnDisable() => densityGrid.DensityFilled -= BuildChunks;

        private void OnDestroy()
        {
            _tables?.Dispose();
        }

        private void BuildChunks()
        {
            ClearChunks();

            var timer = System.Diagnostics.Stopwatch.StartNew();

            if (useBurstJobs)
                BuildChunksBurst();
            else
                BuildChunksManaged();

            timer.Stop();

            if (logTiming)
            {
                Debug.Log($"[CaveChunkManager] {(useBurstJobs ? "Burst jobs" : "Managed")} meshing total: " +
                          $"{timer.Elapsed.TotalMilliseconds:F2} ms, {CountVertices()} vertices");
            }
        }
        
        private void BuildChunksManaged()
        {
            Vector3Int size = densityGrid.Size;

            for (int x = 0; x < size.x; x += chunkSize)
            for (int y = 0; y < size.y; y += chunkSize)
            for (int z = 0; z < size.z; z += chunkSize)
            {
                var start = new Vector3Int(x, y, z);
                var end = Vector3Int.Min(start + Vector3Int.one * chunkSize, size);

                var chunk = Instantiate(chunkPrefab, transform);
                chunk.name = $"Chunk {start}";
                chunk.Build(densityGrid.Density, size, start, end);
            }
        }
        
        private void BuildChunksBurst()
        {
            Vector3Int size = densityGrid.Size;
            var dims = new int3(size.x + 1, size.y + 1, size.z + 1);
            var cells = new int3(size.x, size.y, size.z);

            _tables ??= new MarchingTables();

            int chunksX = (size.x + chunkSize - 1) / chunkSize;
            int chunksY = (size.y + chunkSize - 1) / chunkSize;
            int chunksZ = (size.z + chunkSize - 1) / chunkSize;
            int chunkTotal = chunksX * chunksY * chunksZ;

            var starts = new NativeArray<int3>(chunkTotal, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var ends = new NativeArray<int3>(chunkTotal, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var counts = new NativeArray<int>(chunkTotal, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var offsets = new NativeArray<int>(chunkTotal, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);

            int c = 0;
            for (int x = 0; x < size.x; x += chunkSize)
            for (int y = 0; y < size.y; y += chunkSize)
            for (int z = 0; z < size.z; z += chunkSize)
            {
                var start = new int3(x, y, z);
                starts[c] = start;
                ends[c] = math.min(start + chunkSize, cells);
                c++;
            }

            var timer = System.Diagnostics.Stopwatch.StartNew();

            new CountVerticesJob
            {
                density = densityGrid.Density,
                chunkStarts = starts,
                chunkEnds = ends,
                cornerOffset = _tables.CornerOffset,
                vertexCountTable = _tables.VertexCount,
                dims = dims,
                counts = counts
            }.Schedule(chunkTotal, 1).Complete();

            double countMs = timer.Elapsed.TotalMilliseconds;

            int total = 0;
            int maxCount = 0;
            for (int i = 0; i < chunkTotal; i++)
            {
                offsets[i] = total;
                total += counts[i];
                maxCount = math.max(maxCount, counts[i]);
            }

            double meshMs = 0;
            double applyMs = 0;

            if (total > 0)
            {
                var vertices = new NativeArray<float3>(total, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                var normals = new NativeArray<float3>(total, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);

                timer.Restart();

                new MarchingCubesJob
                {
                    density = densityGrid.Density,
                    chunkStarts = starts,
                    chunkEnds = ends,
                    offsets = offsets,
                    edgeTable = _tables.EdgeTable,
                    triTable = _tables.TriTable,
                    cornerOffset = _tables.CornerOffset,
                    edgePairs = _tables.EdgePairs,
                    dims = dims,
                    vertices = vertices,
                    normals = normals
                }.Schedule(chunkTotal, 1).Complete();

                meshMs = timer.Elapsed.TotalMilliseconds;
                
                var indices = new NativeArray<int>(maxCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < maxCount; i++)
                    indices[i] = i;

                timer.Restart();

                for (int i = 0; i < chunkTotal; i++)
                {
                    if (counts[i] == 0) continue;

                    var chunk = Instantiate(chunkPrefab, transform);
                    chunk.name = $"Chunk {starts[i]}";
                    chunk.ApplyMesh(vertices, normals, indices, offsets[i], counts[i]);
                }

                applyMs = timer.Elapsed.TotalMilliseconds;

                vertices.Dispose();
                normals.Dispose();
                indices.Dispose();
            }

            starts.Dispose();
            ends.Dispose();
            counts.Dispose();
            offsets.Dispose();

            if (logTiming)
            {
                Debug.Log($"[CaveChunkManager] Burst stages: count {countMs:F2} ms, mesh job {meshMs:F2} ms, " +
                          $"upload + collider {applyMs:F2} ms ({chunkTotal} chunks)");
            }
        }
        
        private void ClearChunks()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                child.SetParent(null);
                Destroy(child.gameObject);
            }
        }

        private int CountVertices()
        {
            int sum = 0;
            foreach (Transform child in transform)
            {
                var filter = child.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                    sum += filter.sharedMesh.vertexCount;
            }

            return sum;
        }
    }
}
