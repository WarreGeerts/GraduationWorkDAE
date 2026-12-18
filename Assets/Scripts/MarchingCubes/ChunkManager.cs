using UnityEngine;
using GraduationWorkDAE.CellularAutomata;

namespace GraduationWorkDAE.MarchingCubes
{
    public class CaveChunkManager : MonoBehaviour
    {
        [SerializeField] private DensityGridCA densityGrid;
        [SerializeField] private MarchingCubes chunkPrefab;
        [SerializeField, Min(1)] private int chunkSize = 16;

        private void OnEnable() => densityGrid.DensityFilled += BuildChunks;
        private void OnDisable() => densityGrid.DensityFilled -= BuildChunks;

        private void BuildChunks()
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
                chunk.Build(densityGrid.Density, densityGrid.Size, start, end);
                
            }
        }
    }
}