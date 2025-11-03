using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class WFCTrainer : MonoBehaviour
{
    [Header("Entrada")]
    public TextAsset inputMatrix;   // arrastra tu .txt (IDs separados por espacio/tab/coma)
    [Tooltip("Si quieres tratar bordes como torus (envolver). Normalmente OFF.")]
    public bool wrapEdges = false;

    [Header("Salida")]
    public WFCGrid target;          // arrastra tu WFCGrid en la escena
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

        // 2) Frecuencias -> pesos globales (prior)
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
            foreach (var kv in weight) Debug.Log($"Tile {kv.Key}: peso {kv.Value:F3}");

        // 3) Conteos de adyacencia direccional (simetría incluida)
        // counts[a][dir][b] = veces que vimos b al dir de a
        Dictionary<int, Dictionary<WFCGrid.Dir, Dictionary<int, int>>> counts = new();

        void AddCount(int a, WFCGrid.Dir d, int b)
        {
            if (!counts.ContainsKey(a)) counts[a] = new Dictionary<WFCGrid.Dir, Dictionary<int, int>>();
            if (!counts[a].ContainsKey(d)) counts[a][d] = new Dictionary<int, int>();
            if (!counts[a][d].ContainsKey(b)) counts[a][d][b] = 0;
            counts[a][d][b]++;
        }

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int a = M[y, x];

            // right
            int rx = x + 1, ry = y;
            if (wrapEdges) rx = (x + 1) % w;
            if (rx >= 0 && rx < w)
            {
                int b = M[ry, rx];
                AddCount(a, WFCGrid.Dir.Right, b);
                AddCount(b, WFCGrid.Dir.Left,  a); // simétrica
            }

            // down
            int dx = x, dy = y + 1;
            if (wrapEdges) dy = (y + 1) % h;
            if (dy >= 0 && dy < h)
            {
                int b = M[dy, dx];
                AddCount(a, WFCGrid.Dir.Down, b);
                AddCount(b, WFCGrid.Dir.Up,   a); // simétrica
            }
        }

        // 4) Normalizar a probabilidades condicionales con smoothing (Laplace)
        float alpha = 1f; // evita ceros cuando no tienes ejemplos suficientes
        int[] allIds = freq.Keys.OrderBy(k => k).ToArray();

        var condProb = new Dictionary<int, Dictionary<WFCGrid.Dir, Dictionary<int, float>>>();
        foreach (int a in allIds)
        {
            condProb[a] = new Dictionary<WFCGrid.Dir, Dictionary<int, float>>();
            foreach (WFCGrid.Dir d in System.Enum.GetValues(typeof(WFCGrid.Dir)))
            {
                var map = (counts.ContainsKey(a) && counts[a].ContainsKey(d)) ? counts[a][d] : new Dictionary<int, int>();
                float denom = map.Values.Sum() + alpha * allIds.Length;

                var probMap = new Dictionary<int, float>();
                foreach (int b in allIds)
                {
                    int c = map.ContainsKey(b) ? map[b] : 0;
                    probMap[b] = (c + alpha) / Mathf.Max(denom, 1e-6f); // P(b | a, d)
                }
                condProb[a][d] = probMap;
            }
        }

        // 5) Construir reglas duras (sets compatibles) a partir de keys observadas
        HashSet<int> AllSet = new(allIds);
        HashSet<int> KeysOrAll(int a, WFCGrid.Dir d)
        {
            if (counts.ContainsKey(a) && counts[a].ContainsKey(d) && counts[a][d].Count > 0)
                return new HashSet<int>(counts[a][d].Keys);
            return AllSet; // fallback para no bloquear
        }

        var newRules = new List<WFCGrid.TileRule>();
        foreach (int id in allIds)
        {
            var r = new WFCGrid.TileRule();
            r.id = id;
            r.weight = weight[id];

            r.right = KeysOrAll(id, WFCGrid.Dir.Right).ToArray();
            r.left  = KeysOrAll(id, WFCGrid.Dir.Left ).ToArray();
            r.down  = KeysOrAll(id, WFCGrid.Dir.Down ).ToArray();
            r.up    = KeysOrAll(id, WFCGrid.Dir.Up   ).ToArray();

            newRules.Add(r);
        }

        // 6) Aplicar y generar
        target.rules = newRules;
        target.BuildRuleLookup();
        target.SetDirectionalProbabilities(condProb);
        target.Generate();

        if (logDebug) Debug.Log("WFC generado con reglas + probabilidades direccionales aprendidas.");
    }
}
