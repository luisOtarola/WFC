using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class WFCGrid : MonoBehaviour
{
    public enum Dir { Up = 0, Right = 1, Down = 2, Left = 3 }

    [Serializable]
    public class TileRule
    {
        public int id = 1;                 // 1..N
        public float weight = 1f;          // peso global
        public int[] up;                   // ids compatibles hacia arriba
        public int[] right;                // ids compatibles hacia derecha
        public int[] down;                 // ids compatibles hacia abajo
        public int[] left;                 // ids compatibles hacia izquierda
    }

    [Header("Grid")]
    public int width = 20;
    public int height = 20;
    public GameObject cellPrefab;

    [Header("Visual")]
    public Sprite[] tileSprites;           // index = id-1

    [Header("Rules")]
    public List<TileRule> rules;           // define reglas aquí desde el inspector

    private class Cell
    {
        public List<int> options = new List<int>();
        public bool collapsed = false;
        public GameObject go;              // instancia visual
    }

    private Cell[,] grid;
    private Dictionary<int, TileRule> ruleById;

    void Start()
    {
        BuildRuleLookup();
        Generate();
    }

    public void BuildRuleLookup()
    {
        ruleById = rules.ToDictionary(r => r.id, r => r);
    }
    public void Generate()
    {
        // Asegura que el diccionario esté listo
        if (ruleById == null || ruleById.Count != rules.Count)
            BuildRuleLookup();

        // Limpia si había uno anterior
        foreach (Transform child in transform) Destroy(child.gameObject);

        grid = new Cell[width, height];

        // Inicializa celdas: todas las opciones (todos los ids)
        var allIds = rules.Select(r => r.id).ToList();

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            var c = new Cell();
            c.options = new List<int>(allIds);
            c.go = Instantiate(cellPrefab, new Vector3(x, -y, 0f), Quaternion.identity, transform);
            grid[x, y] = c;
        }

        // Ejecuta colapso
        bool ok = RunWFC();

        if (!ok)
        {
            // Reinicio simple si hubo contradicción
            Debug.LogWarning("Contradicción encontrada. Reintentando...");
            Generate();
        }
        else
        {
            // Pinta resultado
            RenderAll();
        }
    }

    bool RunWFC()
    {
        // Bucle principal: colapsar -> propagar hasta terminar
        while (true)
        {
            var pos = FindLowEntropy();
            if (pos.x < 0) break; // terminado

            if (grid[pos.x, pos.y].options.Count == 0)
                return false; // contradicción

            CollapseCell(pos.x, pos.y);
            if (!PropagateFrom(pos.x, pos.y))
                return false; // contradicción durante propagación
        }
        return true;
    }

    (int x, int y) FindLowEntropy()
    {
        int bestCount = int.MaxValue;
        List<(int x, int y)> candidates = new();

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            var cell = grid[x, y];
            if (cell.collapsed) continue;
            int c = cell.options.Count;
            if (c == 0) return (x, y); // contradicción
            if (c < bestCount)
            {
                bestCount = c;
                candidates.Clear();
                candidates.Add((x, y));
            }
            else if (c == bestCount)
            {
                candidates.Add((x, y));
            }
        }

        if (candidates.Count == 0) return (-1, -1);
        return candidates[UnityEngine.Random.Range(0, candidates.Count)];
    }

    void CollapseCell(int x, int y)
    {
        var cell = grid[x, y];
        if (cell.collapsed) return;

        // Muestreo ponderado por weight global del tile
        int chosen = WeightedPick(cell.options);
        cell.options = new List<int> { chosen };
        cell.collapsed = true;

        SetSprite(cell, chosen);
    }

    int WeightedPick(List<int> ids)
    {
        float total = 0f;
        foreach (var id in ids) total += ruleById[id].weight;
        float r = UnityEngine.Random.value * total;
        float acc = 0f;
        foreach (var id in ids)
        {
            acc += ruleById[id].weight;
            if (r <= acc) return id;
        }
        return ids[^1];
    }

    bool PropagateFrom(int sx, int sy)
    {
        Queue<(int x, int y)> q = new();
        q.Enqueue((sx, sy));

        while (q.Count > 0)
        {
            var (cx, cy) = q.Dequeue();
            var current = grid[cx, cy];

            foreach (Dir d in Enum.GetValues(typeof(Dir)))
            {
                int nx = cx, ny = cy;
                if (d == Dir.Up) ny--;
                else if (d == Dir.Right) nx++;
                else if (d == Dir.Down) ny++;
                else if (d == Dir.Left) nx--;

                if (!InBounds(nx, ny)) continue;

                var neighbor = grid[nx, ny];
                if (neighbor.collapsed) continue;

                // Opciones válidas del vecino, dado lo que hay en current
                var allowed = ComputeAllowedForNeighbor(current.options, d);
                // Intersecar con lo que ya tenía
                int before = neighbor.options.Count;
                neighbor.options = neighbor.options.Where(o => allowed.Contains(o)).ToList();

                if (neighbor.options.Count == 0) return false; // contradicción
                if (neighbor.options.Count < before)
                {
                    q.Enqueue((nx, ny));
                    // Renderizamos aproximado si quedó 1
                    if (neighbor.options.Count == 1) SetSprite(neighbor, neighbor.options[0]);
                }
            }
        }
        return true;
    }

    HashSet<int> ComputeAllowedForNeighbor(List<int> currentOptions, Dir towardNeighbor)
    {
        // Para cada opción actual, tomar sus compatibles en 'towardNeighbor'
        // y unirlos.
        HashSet<int> set = new();
        foreach (var cur in currentOptions)
        {
            var r = ruleById[cur];
            int[] arr = towardNeighbor switch
            {
                Dir.Up    => r.up,
                Dir.Right => r.right,
                Dir.Down  => r.down,
                Dir.Left  => r.left,
                _ => r.up
            };
            foreach (var id in arr) set.Add(id);
        }
        return set;
    }

    bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < width && y < height;

    void RenderAll()
    {
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            var cell = grid[x, y];
            if (cell.options.Count == 1) SetSprite(cell, cell.options[0]);
            else ClearSprite(cell);
        }
    }

    void SetSprite(Cell c, int id)
    {
        var sr = c.go.GetComponent<SpriteRenderer>();
        if (tileSprites != null && id - 1 >= 0 && id - 1 < tileSprites.Length)
            sr.sprite = tileSprites[id - 1];
    }

    void ClearSprite(Cell c)
    {
        var sr = c.go.GetComponent<SpriteRenderer>();
        sr.sprite = null;
    }
}

