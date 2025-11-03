using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class MapViewer : MonoBehaviour
{
    [Header("Input")]
    public TextAsset mapTxt;                   // arrastra tu archivo .txt con IDs
    [Tooltip("Separadores aceptados: espacio, tab o coma.")]
    public bool autoReloadOnStart = true;

    [Header("Rendering")]
    public GameObject cellPrefab;             // Debe tener SpriteRenderer
    public Sprite[] tileSprites;              // id = index+1 (id 1 -> tileSprites[0])
    public bool useColorFallback = false;     // si no hay sprite, colorea por id
    public Vector2 cellSize = Vector2.one;    // tamaño en unidades
    public bool centerMap = true;             // centrar el mapa en (0,0)
    public float paddingAround = 1.0f;        // margen en cámara

    [Header("Gizmos")]
    public bool drawGridGizmos = false;
    public Color gizmoColor = new Color(1,1,1,0.1f);

    // Internos
    int[,] M;
    int width, height;

    void Start()
    {
        if (autoReloadOnStart) RenderMap();
    }

    [ContextMenu("RenderMap")]
    public void RenderMap()
    {
        if (mapTxt == null || cellPrefab == null)
        {
            Debug.LogError("Asigna mapTxt y cellPrefab en el inspector.");
            return;
        }

        if (!ParseMap(mapTxt))
        {
            Debug.LogError("Error al parsear el mapa. Revisa formato del .txt");
            return;
        }

        // Limpia hijos previos
        foreach (Transform child in transform)
            DestroyImmediate(child.gameObject);

        // Calcular origen
        Vector2 origin = Vector2.zero;
        if (centerMap)
        {
            origin = new Vector2(-(width - 1) * 0.5f * cellSize.x, -(height - 1) * 0.5f * cellSize.y);
        }

        // Instanciar celdas
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            Vector3 pos = new Vector3(origin.x + x * cellSize.x, origin.y + (height - 1 - y) * cellSize.y, 0f);
            var go = Instantiate(cellPrefab, pos, Quaternion.identity, this.transform);

            var sr = go.GetComponent<SpriteRenderer>();
            if (sr == null)
            {
                Debug.LogError("El cellPrefab necesita un SpriteRenderer.");
                return;
            }

            int id = M[y, x]; // ojo: M es [fila=y, col=x]
            // Asignar sprite por id (id 1 -> index 0)
            if (tileSprites != null && id - 1 >= 0 && id - 1 < tileSprites.Length && tileSprites[id-1] != null)
            {
                sr.sprite = tileSprites[id - 1];
                sr.color = Color.white;
            }
            else if (useColorFallback)
            {
                sr.sprite = null; // usa el sprite por defecto del prefab o deja null
                sr.color = ColorFromId(id);
            }
            else
            {
                // Sin sprite y sin fallback → deja tal cual
                // Puedes loguear si quieres:
                // Debug.LogWarning($"Sin sprite para id {id}. Activa useColorFallback o agrega sprite.");
            }

            // Ajustar escala si el sprite es 1x1 unidad, esto deja cada celda en cellSize
            go.transform.localScale = new Vector3(cellSize.x, cellSize.y, 1f);
        }

        FrameCamera();
        Debug.Log($"MapViewer: Renderizado {width}x{height} OK.");
    }

    bool ParseMap(TextAsset ta)
    {
        var lines = ta.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        List<int[]> rows = new List<int[]>();
        foreach (var line in lines)
        {
            var parts = line.Trim().Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            try
            {
                rows.Add(parts.Select(int.Parse).ToArray());
            }
            catch (Exception e)
            {
                Debug.LogError($"Línea inválida: \"{line}\". Error: {e.Message}");
                return false;
            }
        }

        if (rows.Count == 0) return false;
        int w = rows[0].Length;
        if (rows.Any(r => r.Length != w))
        {
            Debug.LogError("Todas las filas deben tener el mismo ancho (mismo número de columnas).");
            return false;
        }

        height = rows.Count;
        width = w;
        M = new int[height, width];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                M[y, x] = rows[y][x];

        return true;
    }

    void FrameCamera()
    {
        var cam = Camera.main;
        if (cam == null) return;

        cam.orthographic = true;
        // Centro del map
        Vector3 center = (centerMap)
            ? new Vector3(0f, 0f, -10f)
            : new Vector3((width - 1) * 0.5f * cellSize.x, (height - 1) * 0.5f * cellSize.y, -10f);
        cam.transform.position = center;

        float sizeX = (width * cellSize.x) * 0.5f + paddingAround;
        float sizeY = (height * cellSize.y) * 0.5f + paddingAround;
        // En ortográfico, size controla la altura visible/2
        cam.orthographicSize = Mathf.Max(sizeX * cam.pixelHeight / cam.pixelWidth, sizeY);
    }

    Color ColorFromId(int id)
    {
        // Paleta simple por id (ajústala a gusto)
        // 1=pasto, 2=camino, 3=agua, 4=árbol, 5=hierba
        switch (id)
        {
            case 1: return new Color(0.6f, 0.9f, 0.6f); // pasto
            case 2: return new Color(0.6f, 0.45f, 0.3f); // camino
            case 3: return new Color(0.3f, 0.5f, 1f); // agua
            case 4: return new Color(0.15f, 0.5f, 0.2f); // árbol
            case 5: return new Color(0.8f, 1f, 0.6f); // hierba
            default:
                // colores distintos para ids fuera de 1..5
                UnityEngine.Random.InitState(id * 99991);
                return new Color(UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value);
        }
    }

    void OnDrawGizmos()
    {
        if (!drawGridGizmos || M == null) return;
        Gizmos.color = gizmoColor;

        Vector2 origin = Vector2.zero;
        if (centerMap)
            origin = new Vector2(-(width - 1) * 0.5f * cellSize.x, -(height - 1) * 0.5f * cellSize.y);

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            Vector3 pos = new Vector3(origin.x + x * cellSize.x, origin.y + (height - 1 - y) * cellSize.y, 0f);
            Gizmos.DrawWireCube(pos, new Vector3(cellSize.x, cellSize.y, 0f));
        }
    }
}
