using System.Collections.Generic;
using System.Collections;
using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Screen-space rings and edge arrows for all active fires in the demo.</summary>
public sealed class DemoFireHud : MonoBehaviour
{
    private enum ExtinguisherReaction { Rocket, Spinning, Timer }
    private struct BubbleMessage
    {
        public string title;
        public string body;
        public float duration;
        public bool isIntro;

        public BubbleMessage(string messageTitle, string messageBody, float messageDuration, bool intro)
        {
            title = messageTitle;
            body = messageBody;
            duration = messageDuration;
            isIntro = intro;
        }
    }

    [SerializeField, Min(1f)] private float maximumDetectionDistance = 120f;
    [SerializeField, Min(0f)] private float edgePadding = 44f;
    [SerializeField, Min(16f)] private float ringSize = 54f;
    [SerializeField, Min(16f)] private float arrowSize = 38f;
    [SerializeField] private Color markerColor = new Color(1f, 0.35f, 0.08f, 0.96f);
    [SerializeField, Min(0.1f)] private float introDuration = 4f;

    private static Texture2D ringTexture;
    private static Texture2D arrowTexture;
    private static Texture2D speechBubbleTexture;
    private static GUIStyle distanceStyle;
    private static GUIStyle countStyle;
    private static GUIStyle bubbleTitleStyle;
    private static GUIStyle bubbleTextStyle;
    private static GUIStyle bubbleHintStyle;
    private Camera targetCamera;
    private Animator characterAnimator;
    private Transform headAnchor;
    private DemoFirePatch[] fires = System.Array.Empty<DemoFirePatch>();
    private float nextRefreshTime;
    private readonly Queue<BubbleMessage> messageQueue = new Queue<BubbleMessage>(2);
    private BubbleMessage currentMessage;
    private bool hasCurrentMessage;
    private bool firstFireReactionQueued;
    private float currentMessageExpiresAt;
    private float nextMessageAllowedAt;
    [SerializeField, Min(0f)] private float messageTransitionDelay = 0.45f;
    private string reactionText;
    private string reactionTitle = "Ой!";
    private float nextDangerCheck;
    private bool dangerMessageActive;
    private bool showedRocketReaction;
    private bool showedSpinningReaction;
    private bool showedTimerReaction;
    private bool showedDangerReaction;
    private int fireEntryCount;
    private bool playerWasInFire;
    private bool exitPopupOpen;
    private float timeScaleBeforeExitPopup = 1f;

    public static void NotifyPlayerEnteredFire()
    {
        var hud = FindFirstObjectByType<DemoFireHud>();
        if (hud == null) return;

        hud.fireEntryCount++;
        string line;
        if (hud.fireEntryCount == 1)
            line = "Добре, що костюм вогнетривкий.";
        else if (hud.fireEntryCount == 2)
            line = "Ай, ай, ай... жартую!";
        else
        {
            if (UnityEngine.Random.value >= 0.1f) return;
            line = UnityEngine.Random.value < 0.5f
                ? "Добре, що костюм вогнетривкий."
                : "Ай, ай, ай... жартую!";
        }

        hud.EnqueueMessage("Ой!", line, 3f, false);
    }

    public static void NotifyExtinguisherRocket()
    {
        var hud = FindFirstObjectByType<DemoFireHud>();
        if (hud != null) hud.ShowExtinguisherReaction(ExtinguisherReaction.Rocket);
    }

    public static void NotifyExtinguisherSpinning()
    {
        var hud = FindFirstObjectByType<DemoFireHud>();
        if (hud != null) hud.ShowExtinguisherReaction(ExtinguisherReaction.Spinning);
    }

    public static void NotifyExtinguisherTimer()
    {
        var hud = FindFirstObjectByType<DemoFireHud>();
        if (hud != null) hud.ShowExtinguisherReaction(ExtinguisherReaction.Timer);
    }

    public static void NotifyStageEnding(bool completed)
    {
        var hud = FindFirstObjectByType<DemoFireHud>();
        if (hud == null) return;
        var title = completed ? "Вітаю!" : "Йой!";
        string body;
        if (completed)
        {
            body = "Усі вогнища загашено!\nЕтап перезапуститься за 4 секунди.";
        }
        else
        {
            var first = !hud.showedDangerReaction;
            hud.showedDangerReaction = true;
            var curse = first || UnityEngine.Random.value < 0.25f ? "ААА, *@#@!!!\n" : string.Empty;
            body = curse + "Перезапуск етапу за 4 секунди.";
        }
        hud.EnqueueMessage(title, body, 4f, false);
    }

    private void Awake()
    {
        targetCamera = Camera.main;
        characterAnimator = GetComponentInChildren<Animator>(true);
        headAnchor = FindHeadAnchor(transform);
        EnsureTextures();
    }

    private void Start()
    {
        StartCoroutine(BeginIntroAfterStartup());
    }

    private void OnEnable()
    {
        DemoFirePatch.FireExtinguished += HandleFireExtinguished;
    }

    private void OnDisable()
    {
        DemoFirePatch.FireExtinguished -= HandleFireExtinguished;
    }

    private IEnumerator BeginIntroAfterStartup()
    {
        // Let the terrain switcher finish its first large instantiation before starting the four-second timer.
        yield return null;
        yield return new WaitForEndOfFrame();
        EnqueueMessage(
            "Пожежа!",
            "Я прихопив вогнегасники.\nЧитати інструкцію ніколи тож давай просто закинем їх у вогонь.\n...це ж безпечно! Так. Так?",
            introDuration,
            true);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            if (exitPopupOpen) CloseExitPopup();
            else OpenExitPopup();
        }

        if (exitPopupOpen) return;

        UpdateMessages();
        if (Time.unscaledTime >= nextDangerCheck)
        {
            nextDangerCheck = Time.unscaledTime + 0.2f;
            var inFire = IsPlayerInBurningFire();
            if (inFire && !playerWasInFire) NotifyPlayerEnteredFire();
            playerWasInFire = inFire;

            var terrainSwitcher = FindFirstObjectByType<DemoTerrainSwitcher>();
            var playerInDanger = terrainSwitcher != null && terrainSwitcher.IsPlayerInDanger(transform.position);
            if (playerInDanger && !dangerMessageActive)
            {
                dangerMessageActive = true;
                terrainSwitcher.RestartStageAfterFall();
            }
            else if (!playerInDanger) dangerMessageActive = false;
        }
        if (targetCamera == null) targetCamera = Camera.main;
        if (Time.unscaledTime < nextRefreshTime) return;
        nextRefreshTime = Time.unscaledTime + 0.25f;
        fires = FindObjectsByType<DemoFirePatch>(FindObjectsSortMode.None);
    }

    private bool IsPlayerInBurningFire()
    {
        foreach (var fire in fires)
        {
            if (fire == null || !fire.IsBurning) continue;
            var offset = transform.position - fire.transform.position;
            var contactRadius = fire.ContactRadius + 0.5f;
            if (offset.sqrMagnitude <= contactRadius * contactRadius) return true;
        }
        return false;
    }

    private void OnGUI()
    {
        if (targetCamera == null || ringTexture == null || arrowTexture == null) return;

        var visibleCount = 0;
        var screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        var edgeRect = new Rect(edgePadding, edgePadding, Screen.width - edgePadding * 2f, Screen.height - edgePadding * 2f);
        var pulse = 0.82f + Mathf.Sin(Time.unscaledTime * 4f) * 0.12f;
        var oldColor = GUI.color;
        var oldMatrix = GUI.matrix;

        foreach (var fire in fires)
        {
            if (fire == null || !fire.IsBurning) continue;
            var toFire = fire.transform.position - targetCamera.transform.position;
            if (toFire.sqrMagnitude > maximumDetectionDistance * maximumDetectionDistance) continue;
            visibleCount++;

            var screen = targetCamera.WorldToScreenPoint(fire.transform.position);
            var insideCameraFrame = screen.z > 0f && screen.x >= 0f && screen.x <= Screen.width && screen.y >= 0f && screen.y <= Screen.height;
            if (insideCameraFrame)
            {
                var point = new Vector2(screen.x, Screen.height - screen.y);
                GUI.color = new Color(markerColor.r, markerColor.g, markerColor.b, markerColor.a * pulse);
                GUI.DrawTexture(new Rect(point.x - ringSize * 0.5f, point.y - ringSize * 0.5f, ringSize, ringSize), ringTexture);
                DrawDistanceLabel(point, toFire.magnitude, false);
                continue;
            }

            var direction = new Vector2(screen.x - screenCenter.x, -(screen.y - screenCenter.y));
            if (screen.z < 0f) direction = -direction;
            if (direction.sqrMagnitude < 0.001f) direction = Vector2.up;
            direction.Normalize();
            var edgeDistance = Mathf.Min(
                (direction.x == 0f ? float.PositiveInfinity : (direction.x > 0f ? edgeRect.xMax - screenCenter.x : screenCenter.x - edgeRect.xMin) / Mathf.Abs(direction.x)),
                (direction.y == 0f ? float.PositiveInfinity : (direction.y > 0f ? edgeRect.yMax - screenCenter.y : screenCenter.y - edgeRect.yMin) / Mathf.Abs(direction.y)));
            var edgePoint = screenCenter + direction * edgeDistance;
            var arrowRect = new Rect(edgePoint.x - arrowSize * 0.5f, edgePoint.y - arrowSize * 0.5f, arrowSize, arrowSize);
            GUI.color = new Color(markerColor.r, markerColor.g, markerColor.b, markerColor.a);
            GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 270f, arrowRect.center);
            GUI.DrawTexture(arrowRect, arrowTexture);
            GUI.matrix = oldMatrix;
            DrawDistanceLabel(edgePoint, toFire.magnitude, true);
        }

        GUI.matrix = oldMatrix;
        GUI.color = oldColor;
        DrawCountBadge(visibleCount);
        if (hasCurrentMessage && TryGetBubbleScreenPoint(out var bubbleScreenPoint))
            DrawBubble(bubbleScreenPoint, currentMessage);
        if (exitPopupOpen) DrawExitPopup();
    }

    private void OpenExitPopup()
    {
        if (exitPopupOpen) return;
        exitPopupOpen = true;
        timeScaleBeforeExitPopup = Time.timeScale;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void CloseExitPopup()
    {
        exitPopupOpen = false;
        Time.timeScale = timeScaleBeforeExitPopup;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void DrawExitPopup()
    {
        var oldColor = GUI.color;
        var oldMatrix = GUI.matrix;
        var scale = Mathf.Clamp(Screen.height / 720f, 0.75f, 1.35f);
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
        var width = 380f;
        var height = 210f;
        var rect = new Rect((Screen.width / scale - width) * 0.5f, (Screen.height / scale - height) * 0.5f, width, height);

        GUI.color = new Color(0f, 0f, 0f, 0.68f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width / scale, Screen.height / scale), Texture2D.whiteTexture);
        GUI.color = new Color(0.12f, 0.09f, 0.07f, 0.97f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = new Color(0.95f, 0.35f, 0.12f, 1f);
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 5f), Texture2D.whiteTexture);

        var titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 28, fontStyle = FontStyle.Bold };
        titleStyle.normal.textColor = Color.white;
        var messageStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16, wordWrap = true };
        messageStyle.normal.textColor = new Color(0.85f, 0.82f, 0.78f, 1f);
        GUI.Label(new Rect(rect.x + 20f, rect.y + 22f, rect.width - 40f, 42f), "Вийти з гри?", titleStyle);
        GUI.Label(new Rect(rect.x + 24f, rect.y + 67f, rect.width - 48f, 35f), "Твій прогрес буде втрачено.", messageStyle);

        var buttonWidth = 145f;
        var buttonHeight = 42f;
        var buttonY = rect.y + 132f;
        var cancelRect = new Rect(rect.x + 28f, buttonY, buttonWidth, buttonHeight);
        var quitRect = new Rect(rect.x + rect.width - buttonWidth - 28f, buttonY, buttonWidth, buttonHeight);
        if (GUI.Button(cancelRect, "Продовжити")) CloseExitPopup();
        if (GUI.Button(quitRect, "Вийти"))
        {
            Time.timeScale = timeScaleBeforeExitPopup;
            Application.Quit();
        }

        GUI.matrix = oldMatrix;
        GUI.color = oldColor;
    }

    private Vector3 GetHeadWorldPoint()
    {
        if (characterAnimator != null && characterAnimator.isHuman)
        {
            var humanoidHead = characterAnimator.GetBoneTransform(HumanBodyBones.Head);
            if (humanoidHead != null) return humanoidHead.position + Vector3.up * 0.45f;
        }
        if (headAnchor != null) return headAnchor.position + Vector3.up * 0.45f;
        return transform.position + Vector3.up * 2.75f;
    }

    private bool TryGetBubbleScreenPoint(out Vector2 point)
    {
        var screen = targetCamera.WorldToScreenPoint(GetHeadWorldPoint());
        point = new Vector2(screen.x, Screen.height - screen.y);
        return screen.z > 0f;
    }

    private static Transform FindHeadAnchor(Transform root)
    {
        if (root == null) return null;
        Transform fallback = null;
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(child.name, "Head", StringComparison.OrdinalIgnoreCase)) return child;
            if (fallback == null && child.name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0) fallback = child;
        }
        return fallback;
    }

    private void DrawBubble(Vector2 headScreenPoint, BubbleMessage message)
    {
        if (speechBubbleTexture == null) return;
        var width = Mathf.Min(760f, Screen.width - 32f);
        var height = 220f;
        var x = Mathf.Clamp(headScreenPoint.x - width * 0.5f, 16f, Screen.width - width - 16f);
        var y = Mathf.Clamp(headScreenPoint.y - height - 18f, 12f, Screen.height - height - 12f);
        var rect = new Rect(x, y, width, height);
        GUI.color = Color.white;
        GUI.DrawTexture(rect, speechBubbleTexture);

        if (bubbleTitleStyle == null)
        {
            bubbleTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 30,
                fontStyle = FontStyle.Bold
            };
            bubbleTitleStyle.normal.textColor = new Color(0.78f, 0.12f, 0.05f, 1f);
            bubbleTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 21,
                fontStyle = FontStyle.Bold,
                wordWrap = true
            };
            bubbleTextStyle.normal.textColor = new Color(0.09f, 0.07f, 0.06f, 1f);
            bubbleHintStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Italic
            };
            bubbleHintStyle.normal.textColor = new Color(0.25f, 0.22f, 0.2f, 1f);
        }

        if (!message.isIntro)
        {
            if (string.IsNullOrEmpty(message.body))
            {
                GUI.Label(new Rect(rect.x + 36f, rect.y + 62f, width - 72f, 88f), message.title, bubbleTitleStyle);
                return;
            }
            GUI.Label(new Rect(rect.x + 36f, rect.y + 26f, width - 72f, 40f), message.title, bubbleTitleStyle);
            GUI.Label(new Rect(rect.x + 40f, rect.y + 66f, width - 80f, 110f), message.body, bubbleTextStyle);
            return;
        }

        GUI.Label(new Rect(rect.x + 36f, rect.y + 26f, width - 72f, 40f), message.title, bubbleTitleStyle);
        GUI.Label(new Rect(rect.x + 40f, rect.y + 66f, width - 80f, 90f), message.body, bubbleTextStyle);
        GUI.Label(new Rect(rect.x + 40f, rect.y + 150f, width - 80f, 24f), "Натисни 2 щоб вибрати вогнегасник.", bubbleHintStyle);
    }

    private void ShowExtinguisherReaction(ExtinguisherReaction reaction)
    {
        reactionTitle = "Ой!";
        bool first;
        switch (reaction)
        {
            case ExtinguisherReaction.Rocket:
                first = !showedRocketReaction;
                showedRocketReaction = true;
                if (!first && UnityEngine.Random.value >= 0.25f) return;
                reactionText = UnityEngine.Random.value < 0.5f ? "ааа, не тікай!" : "а вогонь гасити?";
                break;
            case ExtinguisherReaction.Spinning:
                first = !showedSpinningReaction;
                showedSpinningReaction = true;
                if (!first && UnityEngine.Random.value >= 0.25f) return;
                reactionText = "Оу, що це зним?";
                break;
            default:
                first = !showedTimerReaction;
                showedTimerReaction = true;
                if (!first && UnityEngine.Random.value >= 0.25f) return;
                reactionText = "Кинь у нього сокирою якщо не хочеш чекать.";
                break;
        }
        EnqueueMessage(reactionTitle, reactionText, 2f, false);
    }

    private void HandleFireExtinguished(DemoFirePatch fire)
    {
        if (firstFireReactionQueued) return;
        firstFireReactionQueued = true;
        EnqueueMessage("Невже спрацювало!", string.Empty, 2f, false);
    }

    private void EnqueueMessage(string title, string body, float duration, bool isIntro)
    {
        messageQueue.Enqueue(new BubbleMessage(title, body, duration, isIntro));
        if (messageQueue.Count>2)
            messageQueue.Dequeue();
    }

    private void UpdateMessages()
    {
        var keyboard = Keyboard.current;
        var dismissPressed = keyboard != null && (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame);
        if (hasCurrentMessage && (dismissPressed || Time.unscaledTime >= currentMessageExpiresAt))
        {
            hasCurrentMessage = false;
            nextMessageAllowedAt = Time.unscaledTime + messageTransitionDelay;
        }

        if (hasCurrentMessage || messageQueue.Count == 0 || Time.unscaledTime < nextMessageAllowedAt) return;
        currentMessage = messageQueue.Dequeue();
        hasCurrentMessage = true;
        currentMessageExpiresAt = Time.unscaledTime + currentMessage.duration;
    }

    private static void DrawDistanceLabel(Vector2 point, float distance, bool arrow)
    {
        if (distanceStyle == null)
        {
            distanceStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };
            distanceStyle.normal.textColor = Color.white;
        }

        var width = 56f;
        var y = arrow ? point.y + 20f : point.y + 28f;
        var rect = new Rect(point.x - width * 0.5f, y, width, 20f);
        var oldColor = GUI.color;
        GUI.color = new Color(0.08f, 0.04f, 0.02f, 0.82f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(rect, Mathf.RoundToInt(distance) + " m", distanceStyle);
        GUI.color = oldColor;
    }

    private static void DrawCountBadge(int count)
    {
        if (countStyle == null)
        {
            countStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
            countStyle.normal.textColor = Color.white;
        }

        var rect = new Rect(16f, 176f, 148f, 30f);
        var oldColor = GUI.color;
        GUI.color = new Color(0.07f, 0.045f, 0.035f, 0.82f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(rect.x + 10f, rect.y, rect.width - 16f, rect.height), "ВОГНИЩА  " + count, countStyle);
        GUI.color = oldColor;
    }

    private static void EnsureTextures()
    {
        if (ringTexture == null)
        {
            const int size = 64;
            ringTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Fire HUD ring", filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[size * size];
            var center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var distance = Vector2.Distance(new Vector2(x, y), center);
                var alpha = 1f - Mathf.SmoothStep(2.3f, 3.3f, Mathf.Abs(distance - 27f));
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
            ringTexture.SetPixels(pixels);
            ringTexture.Apply(false, true);
        }

        if (arrowTexture == null)
        {
            const int size = 48;
            arrowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Fire HUD edge arrow", filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var inHead = y >= 3 && y <= 29 && Mathf.Abs(x - 23.5f) <= (y - 2) * 0.72f;
                var inStem = y > 23 && y <= 44 && x >= 18 && x <= 29;
                if (inHead || inStem) pixels[y * size + x] = Color.white;
            }
            arrowTexture.SetPixels(pixels);
            arrowTexture.Apply(false, true);
        }

        if (speechBubbleTexture == null)
        {
            const int width = 512;
            const int height = 224;
            speechBubbleTexture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Comic speech bubble", filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[width * height];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var point = new Vector2(x, y);
                var outer = InRoundedRect(point, 8f, 34f, 504f, 216f, 28f) ||
                            InTriangle(point, new Vector2(226f, 39f), new Vector2(286f, 39f), new Vector2(256f, 5f));
                if (!outer) continue;
                var inner = InRoundedRect(point, 15f, 41f, 497f, 209f, 22f) ||
                            InTriangle(point, new Vector2(233f, 46f), new Vector2(279f, 46f), new Vector2(256f, 18f));
                pixels[y * width + x] = inner ? Color.white : new Color(0.035f, 0.03f, 0.025f, 1f);
            }
            speechBubbleTexture.SetPixels(pixels);
            speechBubbleTexture.Apply(false, true);
        }
    }

    private static bool InRoundedRect(Vector2 p, float left, float bottom, float right, float top, float radius)
    {
        if (p.x < left || p.x > right || p.y < bottom || p.y > top) return false;
        var nearest = new Vector2(Mathf.Clamp(p.x, left + radius, right - radius), Mathf.Clamp(p.y, bottom + radius, top - radius));
        return (p - nearest).sqrMagnitude <= radius * radius;
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var ab = (a.x - p.x) * (b.y - p.y) - (b.x - p.x) * (a.y - p.y);
        var bc = (b.x - p.x) * (c.y - p.y) - (c.x - p.x) * (b.y - p.y);
        var ca = (c.x - p.x) * (a.y - p.y) - (a.x - p.x) * (c.y - p.y);
        var hasNegative = ab < 0f || bc < 0f || ca < 0f;
        var hasPositive = ab > 0f || bc > 0f || ca > 0f;
        return !(hasNegative && hasPositive);
    }

    private void OnDestroy()
    {
        if (ringTexture != null) Destroy(ringTexture);
        if (arrowTexture != null) Destroy(arrowTexture);
        if (speechBubbleTexture != null) Destroy(speechBubbleTexture);
        ringTexture = null;
        arrowTexture = null;
        speechBubbleTexture = null;
    }
}
