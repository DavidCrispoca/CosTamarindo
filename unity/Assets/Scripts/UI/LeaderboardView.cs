using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CosTamarindo.Core;
using CosTamarindo.Net;

namespace CosTamarindo.UI
{
    /// <summary>
    /// Pantalla «Top 5»: el leaderboard global del juego.
    ///
    /// Llama a <c>GET /api/leaderboard</c> (público, sin login) y muestra las
    /// cinco mejores puntuaciones reclamadas con su nombre. Si el jugador
    /// reclamó un nombre y está en la tabla, su fila se resalta.
    ///
    /// La UI se construye en runtime igual que <see cref="BookView"/>, usando
    /// la paleta y las fuentes de <see cref="Theme"/> para no romper la estética.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LeaderboardView : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private TMP_FontAsset displayFont;
        [SerializeField] private TMP_FontAsset bodyFont;
        [Tooltip("Fondo de madera de la tarjeta (fondo.png).")]
        [SerializeField] private Sprite backgroundSprite;
        [Tooltip("Título dibujado 'Top 5' (top5.png).")]
        [SerializeField] private Sprite titleSprite;
        [Tooltip("Ícono de cerrar (iconocerrar.png).")]
        [SerializeField] private Sprite closeSprite;

        [Header("Disposición")]
        [SerializeField] private Vector2 cardSize = new Vector2(780f, 790f);
        [SerializeField] private float rowHeight = 78f;
        [SerializeField] private float rowSpacing = 10f;

        private static LeaderboardView activeInstance;
        public static bool AnyOpen => activeInstance != null && activeInstance.IsOpen;
        public static int LastClosedFrame { get; private set; } = -1;

        private static Color PanelColor => Theme.WithAlpha(Theme.Sand, 0.98f);
        private static Color InkColor => Theme.Ink;
        private static Color RowColor => Theme.WithAlpha(Theme.SandDark, 0.55f);
        private static Color MeColor => Theme.WithAlpha(Theme.Gold, 0.55f);

        private GameObject panel;
        private Transform rowsRoot;
        private TMP_Text statusText;
        private Coroutine loadRoutine;
        private bool pausedByMe;

        public bool IsOpen => panel != null && panel.activeSelf;

        private void Awake()
        {
            activeInstance = this;
            BuildInterface();
            WireButton("LeaderboardButton", Toggle); // por si existe en la escena
            EnsureHudButton();                       // y lo crea junto al botón «Libro»
            EnsureGameOverButton();                  // acceso directo al Top 5 al terminar
        }

        private void OnDestroy()
        {
            if (activeInstance == this) activeInstance = null;
        }

        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null) return;

            if (IsOpen && keyboard.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }

            if (IsTypingInInputField()) return;
            if (keyboard.kKey.wasPressedThisFrame) Toggle();
        }

        private static bool IsTypingInInputField()
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null) return false;
            var input = selected.GetComponent<TMP_InputField>();
            return input != null && input.isFocused;
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (panel == null) return;
            panel.SetActive(true);
            panel.transform.SetAsLastSibling();
            PauseGame();
            Refresh();
        }

        public void Close()
        {
            if (panel != null) panel.SetActive(false);
            LastClosedFrame = Time.frameCount;
            if (loadRoutine != null) { StopCoroutine(loadRoutine); loadRoutine = null; }
            ResumeGame();
        }

        private void PauseGame()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing) return;
            pausedByMe = true;
            gm.Pause();
        }

        private void ResumeGame()
        {
            if (!pausedByMe) return;
            pausedByMe = false;
            var gm = GameManager.Instance;
            if (gm != null && gm.State == GameState.Paused) gm.Resume();
        }

        private void Refresh()
        {
            if (rowsRoot == null) return;
            for (int i = rowsRoot.childCount - 1; i >= 0; i--)
                Destroy(rowsRoot.GetChild(i).gameObject);

            SetStatus("Cargando ranking…", Theme.InkSoft);
            loadRoutine = StartCoroutine(LoadLeaderboard());
        }

        private IEnumerator LoadLeaderboard()
        {
            var api = FindApiClient();
            if (api == null)
            {
                SetStatus("Sin conexión: no se pudo cargar el ranking.", Theme.InkSoft);
                yield break;
            }

            ApiResult<LeaderboardResponse> res = null;
            yield return api.GetLeaderboard(5, r => res = r);

            if (res == null || !res.Ok || res.Data == null)
            {
                bool offline = res == null || res.HttpStatus <= 0 || res.ErrorCode == "network_error";
                SetStatus(offline
                    ? "Sin conexión: no se pudo cargar el ranking."
                    : "No se pudo cargar el ranking.", offline ? Theme.InkSoft : Theme.Error);
                yield break;
            }

            var entries = res.Data.entries;
            if (entries == null || entries.Length == 0)
            {
                SetStatus("Aún no hay puntajes. ¡Sé el primero!", Theme.InkSoft);
                yield break;
            }

            SetStatus(string.Empty, Theme.InkSoft);
            BuildRows(entries);
        }

        // ── Construcción de la UI ────────────────────────────────────────

        private void BuildInterface()
        {
            panel = new GameObject("LeaderboardPanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);

            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            var dim = panel.GetComponent<Image>();
            dim.color = Theme.Scrim;
            dim.raycastTarget = true;

            // ── Tarjeta central ──
            var card = new GameObject("Card", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(panel.transform, false);

            var cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = cardSize;
            card.GetComponent<Image>().sprite = backgroundSprite;
            card.GetComponent<Image>().color = backgroundSprite != null ? Color.white : PanelColor;

            // ── Título ──
            if (titleSprite != null)
            {
                var titleImg = new GameObject("Title", typeof(RectTransform), typeof(Image));
                titleImg.transform.SetParent(card.transform, false);
                var titleRt = titleImg.GetComponent<RectTransform>();
                titleRt.anchorMin = new Vector2(0.5f, 1f);
                titleRt.anchorMax = new Vector2(0.5f, 1f);
                titleRt.pivot = new Vector2(0.5f, 1f);
                titleRt.sizeDelta = new Vector2(340f, 68f);
                titleRt.anchoredPosition = new Vector2(0f, -34f);
                var img = titleImg.GetComponent<Image>();
                img.sprite = titleSprite;
                img.color = Color.white;
                img.raycastTarget = false;
                img.preserveAspect = true;
            }
            else
            {
                var title = CreateText(card.transform, "Title", "Top 5", 56f, displayFont, InkColor);
                var titleRt = title.rectTransform;
                titleRt.anchorMin = new Vector2(0.5f, 1f);
                titleRt.anchorMax = new Vector2(0.5f, 1f);
                titleRt.pivot = new Vector2(0.5f, 1f);
                titleRt.sizeDelta = new Vector2(cardSize.x - 96f, 68f);
                titleRt.anchoredPosition = new Vector2(0f, -34f);
            }

            var subtitle = CreateText(card.transform, "Subtitle", "Mejores puntajes", 28f, bodyFont, Theme.InkSoft);
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 20f;
            subtitle.fontSizeMax = 28f;
            var subtitleRt = subtitle.rectTransform;
            subtitleRt.anchorMin = new Vector2(0.5f, 1f);
            subtitleRt.anchorMax = new Vector2(0.5f, 1f);
            subtitleRt.pivot = new Vector2(0.5f, 1f);
            subtitleRt.sizeDelta = new Vector2(cardSize.x - 96f, 38f);
            subtitleRt.anchoredPosition = new Vector2(0f, -106f);

            // ── Contenedor de filas ──
            var rows = new GameObject("Rows", typeof(RectTransform));
            rows.transform.SetParent(card.transform, false);
            rowsRoot = rows.transform;
            var rowsRt = rows.GetComponent<RectTransform>();
            rowsRt.anchorMin = new Vector2(0.5f, 1f);
            rowsRt.anchorMax = new Vector2(0.5f, 1f);
            rowsRt.pivot = new Vector2(0.5f, 1f);
            rowsRt.sizeDelta = new Vector2(cardSize.x - 96f, 5f * rowHeight + 4f * rowSpacing);
            rowsRt.anchoredPosition = new Vector2(0f, -156f);

            // ── Estado (cargando / vacío / error) ──
            statusText = CreateText(card.transform, "Status", string.Empty, 28f, bodyFont, Theme.InkSoft);
            statusText.enableAutoSizing = true;
            statusText.fontSizeMin = 20f;
            statusText.fontSizeMax = 28f;
            statusText.textWrappingMode = TextWrappingModes.Normal;
            var statusRt = statusText.rectTransform;
            statusRt.anchorMin = new Vector2(0.5f, 1f);
            statusRt.anchorMax = new Vector2(0.5f, 1f);
            statusRt.pivot = new Vector2(0.5f, 0.5f);
            statusRt.sizeDelta = new Vector2(cardSize.x - 110f, 140f);
            statusRt.anchoredPosition = new Vector2(0f, -350f);

            // ── Botón cerrar ──
            Button close;
            if (closeSprite != null)
            {
                close = CreateIconButton(card.transform, "CloseLeaderboardButton", closeSprite, new Vector2(96f, 96f));
            }
            else
            {
                close = CreateButton(card.transform, "CloseLeaderboardButton", "Cerrar", 34f, new Vector2(280f, 74f), bodyFont);
            }
            var closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.5f, 0f);
            closeRt.anchorMax = new Vector2(0.5f, 0f);
            closeRt.pivot = new Vector2(0.5f, 0f);
            closeRt.anchoredPosition = new Vector2(0f, 30f);
            close.onClick.AddListener(Close);

            panel.SetActive(false);
        }

        private void BuildRows(LeaderboardEntry[] entries)
        {
            float width = cardSize.x - 96f;
            float y = 0f;

            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                bool me = e.is_me;

                var row = new GameObject("Row_" + (i + 1), typeof(RectTransform), typeof(Image));
                row.transform.SetParent(rowsRoot, false);

                var rt = row.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 1f);
                rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(width, rowHeight);
                rt.anchoredPosition = new Vector2(0f, y);

                row.GetComponent<Image>().color = me ? MeColor : RowColor;
                row.GetComponent<Image>().raycastTarget = false;

                // Número de puesto
                var rank = CreateText(
                    row.transform, "Rank", "#" + (e.rank_position > 0 ? e.rank_position : i + 1),
                    36f, displayFont, InkColor);
                var rankRt = rank.rectTransform;
                rankRt.anchorMin = new Vector2(0f, 0f);
                rankRt.anchorMax = new Vector2(0f, 1f);
                rankRt.pivot = new Vector2(0f, 0.5f);
                rankRt.offsetMin = new Vector2(18f, 4f);
                rankRt.offsetMax = new Vector2(90f, -4f);
                rank.alignment = TextAlignmentOptions.MidlineLeft;
                rank.enableAutoSizing = true;
                rank.fontSizeMin = 22f;
                rank.fontSizeMax = 36f;

                // Nombre
                string name = string.IsNullOrEmpty(e.username) ? "—" : e.username;
                var nameText = CreateText(row.transform, "Name", name, 32f, bodyFont, InkColor);
                var nameRt = nameText.rectTransform;
                nameRt.anchorMin = new Vector2(0f, 0f);
                nameRt.anchorMax = new Vector2(1f, 1f);
                nameRt.pivot = new Vector2(0.5f, 0.5f);
                nameRt.offsetMin = new Vector2(96f, 6f);
                nameRt.offsetMax = new Vector2(-156f, -6f);
                nameText.alignment = TextAlignmentOptions.MidlineLeft;
                nameText.enableAutoSizing = true;
                nameText.fontSizeMin = 20f;
                nameText.fontSizeMax = 32f;
                nameText.textWrappingMode = TextWrappingModes.NoWrap;
                nameText.overflowMode = TextOverflowModes.Ellipsis;

                // Puntaje
                var score = CreateText(row.transform, "Score", e.best_score.ToString(), 36f, displayFont, InkColor);
                var scoreRt = score.rectTransform;
                scoreRt.anchorMin = new Vector2(1f, 0f);
                scoreRt.anchorMax = new Vector2(1f, 1f);
                scoreRt.pivot = new Vector2(1f, 0.5f);
                scoreRt.offsetMin = new Vector2(-148f, 4f);
                scoreRt.offsetMax = new Vector2(-18f, -4f);
                score.alignment = TextAlignmentOptions.MidlineRight;
                score.enableAutoSizing = true;
                score.fontSizeMin = 22f;
                score.fontSizeMax = 36f;
                score.textWrappingMode = TextWrappingModes.NoWrap;

                y -= rowHeight + rowSpacing;
            }
        }

        // ── Utilidades ───────────────────────────────────────────────────

        private void EnsureHudButton()
        {
            // Crea «Top 5» junto al botón «Libro» del HUD, sin depender de la escena.
            var book = GameObject.Find("BookButton");
            if (book == null) return;

            var parent = book.transform.parent;
            var bookRt = book.GetComponent<RectTransform>();
            if (parent == null || bookRt == null) return;
            if (parent.Find("LeaderboardButton") != null) return;

            var go = new GameObject("LeaderboardButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = bookRt.anchorMin;
            rt.anchorMax = bookRt.anchorMax;
            rt.pivot = bookRt.pivot;
            rt.sizeDelta = bookRt.sizeDelta;
            rt.anchoredPosition = bookRt.anchoredPosition + new Vector2(0f, -(bookRt.sizeDelta.y + 14f));

            var image = go.GetComponent<Image>();
            image.color = Theme.Wood;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(Toggle);

            var label = CreateText(go.transform, "Label", "Top 5", 38f, bodyFont, Theme.Sand);
            label.enableAutoSizing = true;
            label.fontSizeMin = 24f;
            label.fontSizeMax = 38f;
            var labelRt = label.rectTransform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(8f, 4f);
            labelRt.offsetMax = new Vector2(-8f, -4f);
        }

        private void EnsureGameOverButton()
        {
            var retry = transform.root.Find("GameOverPanel/Card/RetryButton");
            if (retry == null) return;

            var card = retry.parent;
            if (card.Find("GameOverLeaderboardButton") != null) return;

            var button = CreateButton(card, "GameOverLeaderboardButton", "Top 5", 36f, new Vector2(230f, 80f), bodyFont);
            var rt = button.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(265f, -362f);

            var label = button.GetComponentInChildren<TMP_Text>();
            if (label != null)
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 24f;
                label.fontSizeMax = 36f;
            }
            button.onClick.AddListener(Toggle);
        }

        private ApiClient FindApiClient()
        {
            if (ApiClient.Instance != null) return ApiClient.Instance;
            var existing = FindFirstObjectByType<ApiClient>();
            if (existing != null) return existing;
            var go = new GameObject("ApiClient");
            return go.AddComponent<ApiClient>();
        }

        private void WireButton(string objectName, UnityEngine.Events.UnityAction action)
        {
            var buttons = transform.root.GetComponentsInChildren<Button>(true);
            foreach (var button in buttons)
            {
                if (button.name != objectName) continue;
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(action);
            }
        }

        private void SetStatus(string msg, Color color)
        {
            if (statusText == null) return;
            statusText.text = msg ?? string.Empty;
            statusText.color = color;
        }

        private static TextMeshProUGUI CreateText(
            Transform parent, string name, string content, float size,
            TMP_FontAsset font, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;

            var chosen = font != null ? font : TMP_Settings.defaultFontAsset;
            if (chosen != null) text.font = chosen;

            return text;
        }

        private static Button CreateIconButton(Transform parent, string name, Sprite sprite, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;

            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = Color.white;
            image.raycastTarget = true;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;

            return button;
        }

        private static Button CreateButton(
            Transform parent, string name, string label, float fontSize,
            Vector2 size, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;

            var image = go.GetComponent<Image>();
            image.color = Theme.Wood;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;

            var text = CreateText(go.transform, "Label", label, fontSize, font, Theme.Sand);
            var textRt = text.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;

            return button;
        }
    }
}
