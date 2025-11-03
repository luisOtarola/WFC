using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class WFCTrainer : MonoBehaviour
{
    [Header("Entrada")]
    public TextAsset inputMatrix;   // arrastra entrada.txt aquí
    [Tooltip("Si quieres tratar bordes como torus (envolver). Normalmente OFF.")]
    public bool wrapEdges = false;

    [Header("Salida")]
    public WFCGrid target;          // arrastra tu WFCGrid
    public bool logDebug = true;

    void Start()
    {
        TrainAndGenerate();
    }

    [ContextMenu("TrainAndGenerate")]
    public void TrainAndGenerate()
    {
        if (inputMatrix == null || target == null)
        {
            Debug.LogError("Falta inputMatrix o target (WFCGrid).");
            return;
        }

        // 1) Parsear el TXT a una matriz int[h, w]
        var rows = inputMatrix.text
            .Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Trim().Split(new[]{' ','\t',','}, System.StringSplitOptions.RemoveEmptyEntries)
                          .Select(int.Parse).ToArray())
            .ToList();

        int h = rows.Count;
        int w = rows[0].Length;
        if (rows.Any(r => r.Length != w))
        {
            Debug.LogError("Todas las filas del txt deben tener el mismo ancho.");
            return;
        }

        int[,] M = new int[h, w];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                M[y, x] = rows[y][x];

        if (logDebug) Debug.Log($"Matriz de ejemplo leída: {w}x{h}");

        // 2) Frecuencias -> pesos globales
        Dictionary<int, int> freq = new();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int id = M[y, x];
                if (!freq.ContainsKey(id)) freq[id] = 0;
                freq[id]++;
            }

        float total = freq.Values.Sum();
        Dictionary<int, float> weight = freq.ToDictionary(kv => kv.Key, kv => kv.Value / total);

        if (logDebug)
            foreach (var kv in weight) Debug.Log($"Tile {kv.Key}: peso {kv.Value:F2}");

        // 3) Adyacencias observadas (derecha y abajo)
        Dictionary<int, HashSet<int>> rightOf = new(); // rightOf[a] = {b}
        Dictionary<int, HashSet<int>> downOf  = new(); // downOf[a]  = {b}

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int a = M[y, x];

            // Vecino a la derecha
            int rx = x + 1, ry = y;
            if (wrapEdges) rx = (x + 1) % w;
            if (rx >= 0 && rx < w)
            {
                int b = M[ry, rx];
                if (!rightOf.ContainsKey(a)) rightOf[a] = new HashSet<int>();
                rightOf[a].Add(b);
            }

            // Vecino abajo
            int dx = x, dy = y + 1;
            if (wrapEdges) dy = (y + 1) % h;
            if (dy >= 0 && dy < h)
            {
                int b = M[dy, dx];
                if (!downOf.ContainsKey(a)) downOf[a] = new HashSet<int>();
                downOf[a].Add(b);
            }
        }

        // 4) Invertir para obtener izquierda y arriba (simetría)
        // leftOf[b] contiene a todos los a tales que b aparece a la derecha de a
        Dictionary<int, HashSet<int>> leftOf  = Invert(rightOf);
        Dictionary<int, HashSet<int>> upOf    = Invert(downOf);

        // Relleno de seguridad: si alguna dirección quedó vacía, permitir todos los ids observados
        int[] allIds = freq.Keys.OrderBy(k => k).ToArray();
        HashSet<int> allSet = new(allIds);

        HashSet<int> GetOrAll(Dictionary<int, HashSet<int>> map, int id)
        {
            return map.TryGetValue(id, out var set) && set.Count > 0 ? set : allSet;
        }

        // 5) Construir las reglas del WFCGrid con esos pesos y sets
        var newRules = new List<WFCGrid.TileRule>();
        foreach (int id in allIds)
        {
            var r = new WFCGrid.TileRule();
            r.id = id;
            r.weight = weight[id];

            r.right = GetOrAll(rightOf, id).ToArray();
            r.left  = GetOrAll(leftOf,  id).ToArray();
            r.down  = GetOrAll(downOf,  id).ToArray();
            r.up    = GetOrAll(upOf,    id).ToArray();

            newRules.Add(r);
        }

        // 6) Aplicar y generar
        target.rules = newRules;
        target.BuildRuleLookup();
        target.Generate();

        if (logDebug) Debug.Log("WFC generado con reglas y pesos aprendidos del txt.");
    }

    Dictionary<int, HashSet<int>> Invert(Dictionary<int, HashSet<int>> map)
    {
        var inv = new Dictionary<int, HashSet<int>>();
        foreach (var (a, setB) in map)
        {
            foreach (int b in setB)
            {
                if (!inv.ContainsKey(b)) inv[b] = new HashSet<int>();
                inv[b].Add(a);
            }
        }
        return inv;
    }
}
