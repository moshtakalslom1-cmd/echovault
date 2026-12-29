using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum Suit { Spades, Hearts, Diamonds, Clubs }

public class Card
{
    public Suit suit;
    public int rank;
    public GameObject obj;
    public MeshRenderer bodyRenderer;
    public Material faceMat;
    public Material dimmedMat;

    public Card(Suit s, int r) { suit = s; rank = r; }

    public string RankText()
    {
        switch (rank)
        {
            case 11: return "J";
            case 12: return "Q";
            case 13: return "K";
            case 14: return "A";
            default: return rank.ToString();
        }
    }

    public string SuitSymbol()
    {
        switch (suit)
        {
            case Suit.Spades: return "♠";
            case Suit.Hearts: return "♥";
            case Suit.Diamonds: return "♦";
            default: return "♣";
        }
    }

    public bool IsRed() { return suit == Suit.Hearts || suit == Suit.Diamonds; }
}

public class RoundRecord
{
    public int roundNumber;
    public string bidderInfo;
    public int ourRoundDelta;
    public int theirRoundDelta;
    public int ourTotal;
    public int theirTotal;
}

public class TarneebGame : MonoBehaviour
{
    const int PlayerCount = 4;
    const int TargetScore = 31;

    List<Card>[] hands = new List<Card>[PlayerCount];
    Card[] trick = new Card[PlayerCount];
    int[] tricksWon = new int[PlayerCount];
    int[] teamScore = new int[2];
    List<RoundRecord> scoreHistory = new List<RoundRecord>();

    string[] names = { "أنت", "نوفا", "أطلس (شريكك)", "لونا" };
    string[] charResourceNames = { "char0", "char1", "char2", "char3" };
    Texture2D[] charTextures = new Texture2D[PlayerCount];
    Sprite[] charSprites = new Sprite[PlayerCount];

    Suit trump = Suit.Spades;
    int currentBid = 6;
    int bidderSeat = 0;
    int dealerSeat = 0;
    int leader = 0;
    int leadSuitIndex = -1;
    int activeTurnSeat = -1;

    bool waitingForPlayer = false;
    bool inputLocked = false;
    bool muted = false;

    int playerBidChoice = -1;
    int playerTrumpChoice = -1;

    Camera cam;
    Transform cardsRoot;
    Transform playersRoot;
    Transform[] playerAvatars3D = new Transform[PlayerCount];
    Vector3[] avatarBasePos = new Vector3[PlayerCount];

    Canvas canvas;
    Text scoreText;
    Text infoText;
    Text trumpText;
    Text tricksText;
    Text[] seatBubbles = new Text[PlayerCount];
    Image[] seatBadges = new Image[PlayerCount];

    GameObject bidPanel;
    GameObject trumpPanel;
    GameObject scoreBoardPanel;
    Text scoreBoardRowsText;
    Text scoreBoardHeaderText;
    GameObject endGamePanel;
    Text endGameText;

    AudioSource audioSource;
    Material backMat;
    Dictionary<string, Material> cardFaceMaterials = new Dictionary<string, Material>();
    Dictionary<string, Material> cardDimmedMaterials = new Dictionary<string, Material>();
    Font font;
    Card hovered;

    Vector3[] trickPos = {
        new Vector3(0, 0.14f, -0.85f),
        new Vector3(-1.25f, 0.15f, 0),
        new Vector3(0, 0.16f, 0.85f),
        new Vector3(1.25f, 0.17f, 0)
    };

    void Start()
    {
        font = Resources.Load<Font>("ArabicFont");
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 32);

        for (int i = 0; i < PlayerCount; i++)
        {
            charTextures[i] = Resources.Load<Texture2D>(charResourceNames[i]);
            charSprites[i] = Resources.Load<Sprite>(charResourceNames[i]);
            if (charSprites[i] == null && charTextures[i] != null)
            {
                charSprites[i] = Sprite.Create(
                    charTextures[i],
                    new Rect(0, 0, charTextures[i].width, charTextures[i].height),
                    new Vector2(0.5f, 0.5f),
                    100f
                );
            }
        }

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();

        BuildCardMaterials();
        BuildCamera();
        BuildLights();
        BuildBackground();
        Build3DPlayers();
        BuildUI();

        StartCoroutine(GameLoop());
    }

    void Update()
    {
        Animate3DPlayers();

        if (!waitingForPlayer || inputLocked) return;
        HoverLift();
        if (Input.GetMouseButtonDown(0))
        {
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 50f))
            {
                Transform root = hit.collider.transform.parent;
                if (root == null) return;
                Card picked = hands[0].Find(c => c.obj == root.gameObject);
                if (picked != null && IsLegal(0, picked))
                {
                    waitingForPlayer = false;
                    hovered = null;
                    StartCoroutine(PlayCard(0, picked));
                }
                else if (picked != null)
                {
                    PlaySound(180f, 0.12f);
                    SetArabicText(infoText, "يجب الالتزام بلون الأرض المطروح!");
                }
            }
        }
    }

    void BuildCardMaterials()
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Unlit/Texture");

        Texture2D backTex = CardTextureGenerator.GenerateBackTexture();
        backMat = new Material(sh);
        backMat.mainTexture = backTex;

        foreach (Suit s in Enum.GetValues(typeof(Suit)))
        {
            for (int r = 2; r <= 14; r++)
            {
                string key = s + "_" + r;
                Texture2D tex = CardTextureGenerator.GenerateCardTexture(s, r);

                Material normalMat = new Material(sh);
                normalMat.mainTexture = tex;
                cardFaceMaterials[key] = normalMat;

                Material dimMat = new Material(sh);
                dimMat.mainTexture = tex;
                dimMat.color = new Color(0.68f, 0.68f, 0.72f);
                cardDimmedMaterials[key] = dimMat;
            }
        }
    }

    void BuildCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            GameObject c = new GameObject("Main Camera");
            c.tag = "MainCamera";
            cam = c.AddComponent<Camera>();
            c.AddComponent<AudioListener>();
        }
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.05f, 0.20f, 0.15f);
        cam.transform.position = new Vector3(0, 8.6f, -5.8f);
        cam.transform.rotation = Quaternion.Euler(56f, 0, 0);
        cam.fieldOfView = 52f;

        cardsRoot = new GameObject("Cards").transform;
    }

    void BuildLights()
    {
        foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) l.intensity = 1.0f;

        GameObject pl = new GameObject("Table Light");
        Light light = pl.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.97f, 0.92f);
        light.intensity = 28f;
        light.range = 22f;
        pl.transform.position = new Vector3(0, 5.8f, 0);
    }

    void BuildBackground()
    {
        Texture2D tex = Resources.Load<Texture2D>("table");
        GameObject go = new GameObject("Background Canvas");
        Canvas bg = go.AddComponent<Canvas>();
        bg.renderMode = RenderMode.ScreenSpaceCamera;
        bg.worldCamera = cam;
        bg.planeDistance = 60f;
        bg.sortingOrder = -10;

        if (tex == null)
        {
            cam.backgroundColor = new Color(0.05f, 0.22f, 0.17f);
            return;
        }

        GameObject img = new GameObject("Table Image");
        img.transform.SetParent(go.transform, false);
        RawImage raw = img.AddComponent<RawImage>();
        raw.texture = tex;
        Stretch(img);

        AspectRatioFitter fit = img.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = (float)tex.width / tex.height;
    }

    void Build3DPlayers()
    {
        playersRoot = new GameObject("Players3D").transform;

        Vector3[] fallbackSeats = {
            new Vector3(0f, 0.45f, -4.25f),
            new Vector3(-5.35f, 0.45f, 0.15f),
            new Vector3(0f, 0.45f, 4.25f),
            new Vector3(5.35f, 0.45f, 0.15f)
        };

        for (int i = 0; i < PlayerCount; i++)
        {
            GameObject charRoot = new GameObject("Character_" + i);
            charRoot.transform.SetParent(playersRoot, false);

            Transform existingChair = FindExistingChairForSeat(i, fallbackSeats[i]);
            Vector3 anchorPos = existingChair != null
                ? existingChair.position + new Vector3(0f, 0.72f, 0f)
                : fallbackSeats[i];

            charRoot.transform.position = anchorPos;
            avatarBasePos[i] = anchorPos;
            playerAvatars3D[i] = charRoot.transform;

            if (i == 0) continue;

            GameObject spriteObj = new GameObject("CharacterSprite");
            spriteObj.transform.SetParent(charRoot.transform, false);
            spriteObj.transform.localPosition = new Vector3(0f, 0.85f, 0.05f);

            SpriteRenderer sr = spriteObj.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 10;
            if (charSprites[i] != null) sr.sprite = charSprites[i];

            CharacterBillboard billboard = spriteObj.AddComponent<CharacterBillboard>();
            billboard.height = 1.75f;
            billboard.scaleMultiplier = 1f;
        }
    }

    Transform FindExistingChairForSeat(int seat, Vector3 approx)
    {
        Renderer[] all = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        Transform best = null;
        float bestDist = 4.0f;

        foreach (var r in all)
        {
            string n = r.gameObject.name.ToLowerInvariant();
            if (n.Contains("chair") || n.Contains("seat") || n.Contains("stool"))
            {
                float d = Vector3.Distance(
                    new Vector3(r.transform.position.x, 0f, r.transform.position.z),
                    new Vector3(approx.x, 0f, approx.z)
                );
                if (d < bestDist)
                {
                    bestDist = d;
                    best = r.transform;
                }
            }
        }
        return best;
    }

    void Animate3DPlayers()
    {
        for (int i = 1; i < PlayerCount; i++)
        {
            Transform charRoot = playerAvatars3D[i];
            if (charRoot == null) continue;

            float bob = Mathf.Sin(Time.time * 2.0f + i) * 0.025f;
            float scaleBoost = (activeTurnSeat == i) ? 1.06f : 1.0f;
            charRoot.position = avatarBasePos[i] + new Vector3(0f, bob, 0f);
            charRoot.localScale = Vector3.Lerp(charRoot.localScale, Vector3.one * scaleBoost, Time.deltaTime * 6f);
        }
    }

    void PlaySound(float frequency, float duration)
    {
        if (muted || audioSource == null) return;
        int rate = 22050;
        int count = Mathf.CeilToInt(rate * duration);
        float[] samples = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate;
            samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * t)
                * Mathf.Exp(-6 * t / duration)
                * Mathf.Min(1, t * 400) * 0.16f;
        }
        AudioClip clip = AudioClip.Create("CardSound", count, 1, rate, false);
        clip.SetData(samples, 0);
        audioSource.PlayOneShot(clip);
        Destroy(clip, duration + 0.5f);
    }

    void BuildUI()
    {
        GameObject cgo = new GameObject("Nexus Canvas");
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        cgo.AddComponent<GraphicRaycaster>();

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        GameObject topBar = MakePanel("TopBar", canvas.transform, new Color(0.05f, 0.08f, 0.14f, 0.90f));
        SetRect(topBar, new Vector2(0.08f, 1), new Vector2(0.92f, 1), new Vector2(0, -84), new Vector2(0, -10));

        scoreText = MakeText("Score", topBar.transform, "فريقنا: 0  |  الخصم: 0", 32, TextAnchor.MiddleCenter, Color.white);
        Stretch(scoreText.gameObject);

        trumpText = MakeText("Trump", topBar.transform, "الطرنيب: -", 25, TextAnchor.MiddleLeft, new Color(1f, 0.85f, 0.3f));
        SetRect(trumpText.gameObject, new Vector2(0, 0), new Vector2(0.32f, 1), new Vector2(28, 0), Vector2.zero);

        tricksText = MakeText("Tricks", topBar.transform, "الأكلات: 0 - 0", 25, TextAnchor.MiddleRight, new Color(0.6f, 0.95f, 1f));
        SetRect(tricksText.gameObject, new Vector2(0.68f, 0), new Vector2(1, 1), Vector2.zero, new Vector2(-28, 0));

        Button sbBtn = MakeButton("جدول النتائج", canvas.transform, new Vector2(0.015f, 0.85f), new Vector2(0.145f, 0.915f), ToggleScoreBoard);
        sbBtn.GetComponent<Image>().color = new Color(0.12f, 0.25f, 0.42f, 0.95f);

        infoText = MakeText("Info", canvas.transform, "", 32, TextAnchor.MiddleCenter, Color.white);
        SetRect(infoText.gameObject, new Vector2(0.20f, 0.31f), new Vector2(0.80f, 0.39f), Vector2.zero, Vector2.zero);

        for (int i = 0; i < PlayerCount; i++)
        {
            GameObject badge = MakePanel("Seat" + i, canvas.transform, new Color(0.06f, 0.11f, 0.19f, 0.92f));
            seatBadges[i] = badge.GetComponent<Image>();
            Vector2 a = SeatAnchor(i);
            SetRect(badge, a, a, new Vector2(-148, -38), new Vector2(148, 38));

            GameObject picObj = new GameObject("AvatarPic");
            picObj.transform.SetParent(badge.transform, false);
            RawImage raw = picObj.AddComponent<RawImage>();
            if (charTextures[i] != null) raw.texture = charTextures[i];
            else raw.color = new Color(0.25f, 0.5f, 0.8f);
            SetRect(picObj, new Vector2(0.04f, 0.12f), new Vector2(0.26f, 0.88f), Vector2.zero, Vector2.zero);

            Text label = MakeText("Name", badge.transform, names[i], 23, TextAnchor.MiddleCenter, Color.white);
            SetRect(label.gameObject, new Vector2(0.28f, 0f), new Vector2(0.98f, 1f), Vector2.zero, Vector2.zero);

            seatBubbles[i] = MakeText("Bubble", canvas.transform, "", 36, TextAnchor.MiddleCenter, new Color(1f, 0.92f, 0.4f));
            Vector2 bubbleOffset = (i == 2) ? new Vector2(-150, -95) : new Vector2(-150, 44);
            SetRect(seatBubbles[i].gameObject, a, a, bubbleOffset, bubbleOffset + new Vector2(300, 65));
        }

        BuildChatPanel();
        BuildBiddingUI();
        BuildTrumpUI();
        BuildScoreBoardUI();
        BuildEndGameUI();
    }

    void HighlightTurn(int seat)
    {
        activeTurnSeat = seat;
        for (int i = 0; i < PlayerCount; i++)
        {
            if (seatBadges[i] != null)
                seatBadges[i].color = (i == seat)
                    ? new Color(0.15f, 0.62f, 0.88f, 0.96f)
                    : new Color(0.06f, 0.11f, 0.19f, 0.92f);
        }
    }

    Vector2 SeatAnchor(int seat)
    {
        switch (seat)
        {
            case 0: return new Vector2(0.50f, 0.06f);
            case 1: return new Vector2(0.09f, 0.36f);
            case 2: return new Vector2(0.50f, 0.955f);
            default: return new Vector2(0.91f, 0.36f);
        }
    }

    void BuildBiddingUI()
    {
        bidPanel = MakePanel("BidPanel", canvas.transform, new Color(0.05f, 0.08f, 0.14f, 0.95f));
        SetRect(bidPanel, new Vector2(0.25f, 0.42f), new Vector2(0.75f, 0.62f), Vector2.zero, Vector2.zero);

        Text title = MakeText("BidTitle", bidPanel.transform, "اختر طلبك (7 إلى 13) أو باس", 28, TextAnchor.UpperCenter, new Color(1f, 0.85f, 0.3f));
        SetRect(title.gameObject, new Vector2(0, 0.65f), new Vector2(1, 0.95f), Vector2.zero, Vector2.zero);

        for (int b = 7; b <= 13; b++)
        {
            int val = b;
            float idx = b - 7;
            float w = 1f / 8f;
            MakeButton(val.ToString(), bidPanel.transform,
                new Vector2(w * idx + 0.01f, 0.15f),
                new Vector2(w * (idx + 1) - 0.01f, 0.58f),
                () => { playerBidChoice = val; });
        }

        Button passBtn = MakeButton("باس", bidPanel.transform,
            new Vector2(7f / 8f + 0.01f, 0.15f),
            new Vector2(0.99f, 0.58f),
            () => { playerBidChoice = 0; });
        passBtn.GetComponent<Image>().color = new Color(0.75f, 0.2f, 0.2f, 0.95f);

        bidPanel.SetActive(false);
    }

    void BuildTrumpUI()
    {
        trumpPanel = MakePanel("TrumpPanel", canvas.transform, new Color(0.05f, 0.08f, 0.14f, 0.95f));
        SetRect(trumpPanel, new Vector2(0.28f, 0.42f), new Vector2(0.72f, 0.62f), Vector2.zero, Vector2.zero);

        Text title = MakeText("TrumpTitle", trumpPanel.transform, "اختر نوع الطرنيب", 30, TextAnchor.UpperCenter, new Color(1f, 0.85f, 0.3f));
        SetRect(title.gameObject, new Vector2(0, 0.65f), new Vector2(1, 0.95f), Vector2.zero, Vector2.zero);

        string[] symbols = { "♠ بستوني", "♥ كبة", "♦ ديناري", "♣ سباتي" };
        for (int i = 0; i < 4; i++)
        {
            int sIdx = i;
            float w = 0.25f;
            Button btn = MakeButton(symbols[i], trumpPanel.transform,
                new Vector2(w * i + 0.015f, 0.15f),
                new Vector2(w * (i + 1) - 0.015f, 0.58f),
                () => { playerTrumpChoice = sIdx; });
            if (i == 1 || i == 2)
                btn.GetComponent<Image>().color = new Color(0.7f, 0.15f, 0.2f, 0.95f);
        }

        trumpPanel.SetActive(false);
    }

    void BuildScoreBoardUI()
    {
        scoreBoardPanel = MakePanel("ScoreBoardPanel", canvas.transform, new Color(0.04f, 0.07f, 0.13f, 0.97f));
        SetRect(scoreBoardPanel, new Vector2(0.21f, 0.20f), new Vector2(0.79f, 0.80f), Vector2.zero, Vector2.zero);

        Text title = MakeText("SBTitle", scoreBoardPanel.transform, "سجل الجولات والمجموع", 32, TextAnchor.MiddleCenter, new Color(1f, 0.86f, 0.34f));
        SetRect(title.gameObject, new Vector2(0.05f, 0.86f), new Vector2(0.95f, 0.97f), Vector2.zero, Vector2.zero);

        GameObject headerBg = MakePanel("HeaderBg", scoreBoardPanel.transform, new Color(0.11f, 0.21f, 0.35f, 0.95f));
        SetRect(headerBg, new Vector2(0.04f, 0.76f), new Vector2(0.96f, 0.85f), Vector2.zero, Vector2.zero);

        scoreBoardHeaderText = MakeText("Header", headerBg.transform,
            "الجولة   |   الطلب   |   فريقنا (+/-)   |   الخصم (+/-)   |   المجموع",
            23, TextAnchor.MiddleCenter, Color.white);
        Stretch(scoreBoardHeaderText.gameObject);

        GameObject rowsBg = MakePanel("RowsBg", scoreBoardPanel.transform, new Color(0.06f, 0.10f, 0.18f, 0.85f));
        SetRect(rowsBg, new Vector2(0.04f, 0.18f), new Vector2(0.96f, 0.74f), Vector2.zero, Vector2.zero);

        scoreBoardRowsText = MakeText("Rows", rowsBg.transform,
            "لم تكتمل أي جولة بعد", 25, TextAnchor.UpperCenter, new Color(0.92f, 0.96f, 1f));
        SetRect(scoreBoardRowsText.gameObject, new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f), Vector2.zero, Vector2.zero);

        Button closeBtn = MakeButton("إغلاق الجدول", scoreBoardPanel.transform,
            new Vector2(0.36f, 0.04f), new Vector2(0.64f, 0.14f),
            () => scoreBoardPanel.SetActive(false));
        closeBtn.GetComponent<Image>().color = new Color(0.75f, 0.20f, 0.26f, 0.95f);

        scoreBoardPanel.SetActive(false);
    }

    void ToggleScoreBoard()
    {
        RefreshScoreBoardText();
        scoreBoardPanel.SetActive(!scoreBoardPanel.activeSelf);
    }

    void RefreshScoreBoardText()
    {
        if (scoreHistory.Count == 0)
        {
            SetArabicText(scoreBoardRowsText, "لم تكتمل أي جولة بعد — النتيجة الحالية: 0 مقابل 0");
            return;
        }

        StringBuilder sb = new StringBuilder();
        foreach (var r in scoreHistory)
        {
            string ourSign = r.ourRoundDelta >= 0 ? "+" + r.ourRoundDelta : r.ourRoundDelta.ToString();
            string theirSign = r.theirRoundDelta >= 0 ? "+" + r.theirRoundDelta : r.theirRoundDelta.ToString();
            sb.AppendLine($"جولة {r.roundNumber}  |  {r.bidderInfo}  |  {ourSign}  |  {theirSign}  |  ({r.ourTotal} - {r.theirTotal})");
        }
        sb.AppendLine("--------------------------------------------------");
        sb.AppendLine($"المجموع الكلي: فريقنا ({teamScore[0]})  —  الخصم ({teamScore[1]})");
        SetArabicText(scoreBoardRowsText, sb.ToString());
    }

    void BuildEndGameUI()
    {
        endGamePanel = MakePanel("EndPanel", canvas.transform, new Color(0.03f, 0.05f, 0.1f, 0.96f));
        SetRect(endGamePanel, new Vector2(0.24f, 0.32f), new Vector2(0.76f, 0.70f), Vector2.zero, Vector2.zero);

        endGameText = MakeText("EndText", endGamePanel.transform, "", 36, TextAnchor.MiddleCenter, Color.white);
        SetRect(endGameText.gameObject, new Vector2(0.05f, 0.36f), new Vector2(0.95f, 0.9f), Vector2.zero, Vector2.zero);

        MakeButton("عرض جدول النتائج", endGamePanel.transform,
            new Vector2(0.12f, 0.12f), new Vector2(0.46f, 0.30f),
            () => { ToggleScoreBoard(); });

        MakeButton("مباراة جديدة", endGamePanel.transform,
            new Vector2(0.54f, 0.12f), new Vector2(0.88f, 0.30f),
            () => {
                teamScore[0] = 0;
                teamScore[1] = 0;
                scoreHistory.Clear();
                endGamePanel.SetActive(false);
                StartCoroutine(GameLoop());
            });

        endGamePanel.SetActive(false);
    }

    GameObject MakePanel(string n, Transform parent, Color c)
    {
        GameObject g = new GameObject(n);
        g.transform.SetParent(parent, false);
        Image img = g.AddComponent<Image>();
        img.color = c;
        return g;
    }

    Text MakeText(string n, Transform parent, string s, int size, TextAnchor anchor, Color c)
    {
        GameObject g = new GameObject(n);
        g.transform.SetParent(parent, false);
        Text t = g.AddComponent<Text>();
        t.font = font;
        t.text = ArabicFixer.Fix(s);
        t.fontSize = size;
        t.alignment = anchor;
        t.color = c;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    void SetArabicText(Text t, string s)
    {
        if (t != null) t.text = ArabicFixer.Fix(s);
    }

    void SetRect(GameObject g, Vector2 amin, Vector2 amax, Vector2 omin, Vector2 omax)
    {
        RectTransform r = g.GetComponent<RectTransform>();
        if (r == null) r = g.AddComponent<RectTransform>();
        r.anchorMin = amin;
        r.anchorMax = amax;
        r.offsetMin = omin;
        r.offsetMax = omax;
    }

    void Stretch(GameObject g) { SetRect(g, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero); }

    Button MakeButton(string label, Transform parent, Vector2 amin, Vector2 amax, UnityEngine.Events.UnityAction onClick)
    {
        GameObject g = MakePanel(label + "Button", parent, new Color(0.12f, 0.48f, 0.78f, 0.95f));
        SetRect(g, amin, amax, Vector2.zero, Vector2.zero);
        Button b = g.AddComponent<Button>();
        b.onClick.AddListener(onClick);
        Text t = MakeText("Label", g.transform, label, 25, TextAnchor.MiddleCenter, Color.white);
        Stretch(t.gameObject);
        return b;
    }

    string[] emojis = { "👍", "😂", "🔥", "😮", "👏", "😎" };

    void BuildChatPanel()
    {
        GameObject chatPanel = MakePanel("EmojiChat", canvas.transform, new Color(0, 0, 0, 0.5f));
        SetRect(chatPanel, new Vector2(0.02f, 0.02f), new Vector2(0.3f, 0.09f), Vector2.zero, Vector2.zero);
        for (int i = 0; i < emojis.Length; i++)
        {
            int idx = i;
            float w = 1f / emojis.Length;
            MakeButton(emojis[i], chatPanel.transform, new Vector2(w * i, 0), new Vector2(w * (i + 1), 1), () => SendEmoji(0, emojis[idx]));
        }
        MakeButton("الصوت", canvas.transform, new Vector2(0.88f, 0.02f), new Vector2(0.98f, 0.08f), () => { muted = !muted; });
    }

    void SendEmoji(int seat, string e)
    {
        StartCoroutine(ShowBubble(seat, e));
        PlaySound(880f, 0.08f);
    }

    IEnumerator ShowBubble(int seat, string e)
    {
        SetArabicText(seatBubbles[seat], e);
        yield return new WaitForSeconds(2.2f);
        if (seatBubbles[seat].text == ArabicFixer.Fix(e)) seatBubbles[seat].text = "";
    }

    List<Card> BuildDeck()
    {
        List<Card> deck = new List<Card>();
        foreach (Suit s in Enum.GetValues(typeof(Suit)))
            for (int r = 2; r <= 14; r++)
                deck.Add(new Card(s, r));

        for (int i = deck.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            Card tmp = deck[i]; deck[i] = deck[j]; deck[j] = tmp;
        }
        return deck;
    }

    void Deal()
    {
        foreach (Transform c in cardsRoot) Destroy(c.gameObject);
        List<Card> deck = BuildDeck();
        for (int p = 0; p < PlayerCount; p++)
        {
            hands[p] = deck.GetRange(p * 13, 13);
            hands[p].Sort((a, b) => a.suit != b.suit ? a.suit.CompareTo(b.suit) : b.rank.CompareTo(a.rank));
            tricksWon[p] = 0;
        }
        for (int i = 0; i < PlayerCount; i++) trick[i] = null;
    }

    GameObject CreateCardObject(Card c, bool faceUp)
    {
        string key = c.suit + "_" + c.rank;
        c.faceMat = cardFaceMaterials[key];
        c.dimmedMat = cardDimmedMaterials[key];

        GameObject root = new GameObject("Card " + c.RankText() + c.SuitSymbol());
        root.transform.SetParent(cardsRoot, false);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = new Vector3(0.84f, 0.018f, 1.24f);
        body.GetComponent<MeshRenderer>().material = backMat;

        BoxCollider bc = body.GetComponent<BoxCollider>();
        bc.size = new Vector3(1.05f, 8f, 1.05f);

        GameObject faceQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(faceQuad.GetComponent<Collider>());
        faceQuad.name = "FaceQuad";
        faceQuad.transform.SetParent(root.transform, false);
        faceQuad.transform.localPosition = new Vector3(0f, 0.011f, 0f);
        faceQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        faceQuad.transform.localScale = new Vector3(0.84f, 1.24f, 1f);

        c.bodyRenderer = faceQuad.GetComponent<MeshRenderer>();
        c.bodyRenderer.material = faceUp ? c.faceMat : backMat;

        c.obj = root;
        return root;
    }

    void RevealCard(Card c)
    {
        if (c.obj == null || c.bodyRenderer == null) return;
        c.bodyRenderer.material = c.faceMat;
    }

    void LayoutHands()
    {
        LayoutHuman();
        for (int p = 1; p < PlayerCount; p++) LayoutOpponent(p);
    }

    void LayoutHuman()
    {
        List<Card> h = hands[0];
        int n = h.Count;
        float spacing = 0.62f;
        float startX = -(n - 1) * spacing * 0.5f;
        for (int i = 0; i < n; i++)
        {
            Card c = h[i];
            if (c.obj == null) CreateCardObject(c, true);
            bool legal = !waitingForPlayer || IsLegal(0, c);
            c.bodyRenderer.material = legal ? c.faceMat : c.dimmedMat;

            float lift = (waitingForPlayer && legal) ? 0.09f : 0f;
            c.obj.transform.position = new Vector3(startX + i * spacing, 0.18f + i * 0.005f + lift, -2.85f);
            c.obj.transform.rotation = Quaternion.Euler(-24f, 0f, (i - (n - 1) * 0.5f) * -1.4f);
        }
    }

    void LayoutOpponent(int p)
    {
        List<Card> h = hands[p];
        int n = h.Count;
        float spacing = 0.20f;
        for (int i = 0; i < n; i++)
        {
            Card c = h[i];
            if (c.obj == null) CreateCardObject(c, false);
            float off = (i - (n - 1) * 0.5f) * spacing;
            Vector3 pos;
            Quaternion rot;
            if (p == 2) { pos = new Vector3(off, 0.1f, 3.0f); rot = Quaternion.Euler(0, 180f, 0); }
            else if (p == 1) { pos = new Vector3(-4.6f, 0.1f, off); rot = Quaternion.Euler(0, 90f, 0); }
            else { pos = new Vector3(4.6f, 0.1f, off); rot = Quaternion.Euler(0, -90f, 0); }
            c.obj.transform.position = pos;
            c.obj.transform.rotation = rot;
        }
    }

    IEnumerator MoveCard(Card c, Vector3 targetPos, Quaternion targetRot, float time)
    {
        if (c.obj == null) yield break;
        Transform t = c.obj.transform;
        Vector3 startPos = t.position;
        Quaternion startRot = t.rotation;
        float e = 0f;
        while (e < time)
        {
            e += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, e / time);
            t.position = Vector3.Lerp(startPos, targetPos, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.55f;
            t.rotation = Quaternion.Slerp(startRot, targetRot, k);
            yield return null;
        }
        t.position = targetPos;
        t.rotation = targetRot;
    }

    void HoverLift()
    {
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Card now = null;
        if (Physics.Raycast(ray, out RaycastHit hit, 50f) && hit.collider.transform.parent != null)
            now = hands[0].Find(c => c.obj == hit.collider.transform.parent.gameObject);

        if (now != null && !IsLegal(0, now)) now = null;

        if (now != hovered)
        {
            if (hovered != null && hovered.obj != null && hands[0].Contains(hovered))
                hovered.obj.transform.position -= Vector3.up * 0.28f;
            if (now != null)
                now.obj.transform.position += Vector3.up * 0.28f;
            hovered = now;
        }
    }

    bool IsLegal(int seat, Card c)
    {
        if (leadSuitIndex < 0) return true;
        Suit lead = (Suit)leadSuitIndex;
        bool hasLead = hands[seat].Any(x => x.suit == lead);
        return !hasLead || c.suit == lead;
    }

    int Team(int seat) { return seat % 2; }

    int TrickWinner()
    {
        int best = leader;
        for (int k = 1; k < PlayerCount; k++)
        {
            int s = (leader + k) % PlayerCount;
            if (Beats(trick[s], trick[best])) best = s;
        }
        return best;
    }

    bool Beats(Card a, Card b)
    {
        if (a.suit == b.suit) return a.rank > b.rank;
        if (a.suit == trump) return true;
        return false;
    }

    int EvaluateHandForBid(int seat, out Suit bestSuit)
    {
        bestSuit = Suit.Spades;
        int maxScore = -1;
        foreach (Suit s in Enum.GetValues(typeof(Suit)))
        {
            int count = hands[seat].Count(c => c.suit == s);
            int highCards = hands[seat].Count(c => c.suit == s && c.rank >= 11);
            int sideAces = hands[seat].Count(c => c.suit != s && c.rank == 14);
            int score = count * 2 + highCards * 2 + sideAces * 2;
            if (score > maxScore)
            {
                maxScore = score;
                bestSuit = s;
            }
        }
        if (maxScore >= 21) return 10;
        if (maxScore >= 18) return 9;
        if (maxScore >= 15) return 8;
        if (maxScore >= 12) return 7;
        return 0;
    }

    Card ChooseAICard(int seat)
    {
        List<Card> legal = hands[seat].Where(c => IsLegal(seat, c)).ToList();
        if (legal.Count == 1) return legal[0];

        if (leadSuitIndex < 0)
        {
            Card ace = legal.FirstOrDefault(c => c.rank == 14 && c.suit != trump);
            if (ace != null) return ace;
            return legal.OrderBy(c => c.suit == trump ? 1 : 0).ThenByDescending(c => c.rank).First();
        }

        int currentBestSeat = leader;
        for (int k = 1; k < PlayerCount; k++)
        {
            int s = (leader + k) % PlayerCount;
            if (trick[s] != null && Beats(trick[s], trick[currentBestSeat]))
                currentBestSeat = s;
        }

        Card currentBestCard = trick[currentBestSeat];
        bool partnerWinning = (Team(currentBestSeat) == Team(seat));

        if (partnerWinning && currentBestCard.rank >= 12)
            return legal.OrderBy(c => c.suit == trump ? 1 : 0).ThenBy(c => c.rank).First();

        List<Card> winners = legal.Where(c => Beats(c, currentBestCard)).ToList();
        if (winners.Count > 0)
            return winners.OrderBy(c => c.suit == trump ? 1 : 0).ThenBy(c => c.rank).First();

        return legal.OrderBy(c => c.suit == trump ? 1 : 0).ThenBy(c => c.rank).First();
    }

    IEnumerator GameLoop()
    {
        int roundNum = 1;
        while (teamScore[0] < TargetScore && teamScore[1] < TargetScore)
        {
            yield return StartCoroutine(PlayRound(roundNum));
            roundNum++;
            dealerSeat = (dealerSeat + 1) % PlayerCount;
        }

        bool weWon = teamScore[0] >= TargetScore;
        SetArabicText(endGameText, weWon
            ? $"مبروك! فاز فريقك بنتيجة {teamScore[0]} مقابل {teamScore[1]}"
            : $"حظ أوفر! فاز الخصم بنتيجة {teamScore[1]} مقابل {teamScore[0]}");
        endGamePanel.SetActive(true);
        PlaySound(weWon ? 660f : 220f, 0.4f);
    }

    IEnumerator PlayRound(int roundNum)
    {
        inputLocked = true;
        Deal();
        LayoutHands();
        UpdateTopUI();
        SetArabicText(infoText, $"الجولة {roundNum} - مرحلة المزايدة");
        yield return new WaitForSeconds(0.8f);

        bool validBidFound = false;
        while (!validBidFound)
        {
            currentBid = 6;
            bidderSeat = -1;
            int turn = (dealerSeat + 1) % PlayerCount;

            for (int i = 0; i < PlayerCount; i++)
            {
                int seat = (turn + i) % PlayerCount;
                HighlightTurn(seat);

                if (seat == 0)
                {
                    playerBidChoice = -1;
                    bidPanel.SetActive(true);
                    SetArabicText(infoText, currentBid > 6
                        ? $"أعلى طلب حالي: {currentBid} — دورك للمزايدة"
                        : "دورك لافتتاح المزايدة");

                    while (playerBidChoice == -1) yield return null;
                    bidPanel.SetActive(false);

                    if (playerBidChoice > currentBid)
                    {
                        currentBid = playerBidChoice;
                        bidderSeat = 0;
                        StartCoroutine(ShowBubble(0, currentBid.ToString()));
                    }
                    else
                    {
                        StartCoroutine(ShowBubble(0, "باس"));
                    }
                }
                else
                {
                    yield return new WaitForSeconds(0.65f);
                    int aiWant = EvaluateHandForBid(seat, out _);
                    if (aiWant > currentBid)
                    {
                        currentBid = aiWant;
                        bidderSeat = seat;
                        StartCoroutine(ShowBubble(seat, currentBid.ToString()));
                        PlaySound(520f, 0.08f);
                    }
                    else
                    {
                        StartCoroutine(ShowBubble(seat, "باس"));
                    }
                }
            }

            if (bidderSeat != -1)
            {
                validBidFound = true;
            }
            else
            {
                SetArabicText(infoText, "الجميع قال باس! إعادة توزيع الورق...");
                yield return new WaitForSeconds(1.2f);
                Deal();
                LayoutHands();
            }
        }

        HighlightTurn(bidderSeat);
        if (bidderSeat == 0)
        {
            playerTrumpChoice = -1;
            trumpPanel.SetActive(true);
            SetArabicText(infoText, $"طلبت {currentBid} — اختر الطرنيب");
            while (playerTrumpChoice == -1) yield return null;
            trumpPanel.SetActive(false);
            trump = (Suit)playerTrumpChoice;
        }
        else
        {
            SetArabicText(infoText, $"{names[bidderSeat]} يختار الطرنيب لطلب {currentBid}...");
            yield return new WaitForSeconds(0.9f);
            EvaluateHandForBid(bidderSeat, out trump);
        }

        UpdateTopUI();
        StartCoroutine(ShowBubble(bidderSeat, $"{currentBid} {SuitNameArabic(trump)}"));
        SetArabicText(infoText, $"الطلب: {currentBid} ({names[bidderSeat]}) | الطرنيب: {SuitNameArabic(trump)}");
        yield return new WaitForSeconds(1.2f);

        leader = bidderSeat;
        for (int t = 0; t < 13; t++)
        {
            leadSuitIndex = -1;
            for (int i = 0; i < PlayerCount; i++) trick[i] = null;

            for (int k = 0; k < PlayerCount; k++)
            {
                int seat = (leader + k) % PlayerCount;
                HighlightTurn(seat);

                if (seat == 0)
                {
                    inputLocked = false;
                    waitingForPlayer = true;
                    LayoutHuman();
                    SetArabicText(infoText, "دورك للعب ورقة");
                    while (waitingForPlayer) yield return null;
                    inputLocked = true;
                }
                else
                {
                    yield return new WaitForSeconds(0.55f);
                    Card aiCard = ChooseAICard(seat);
                    yield return StartCoroutine(PlayCard(seat, aiCard));
                }
            }

            yield return new WaitForSeconds(0.75f);
            int winner = TrickWinner();
            tricksWon[winner]++;
            leader = winner;
            UpdateTopUI();

            Vector3 sweepTarget = SeatAnchorWorld(winner);
            for (int i = 0; i < PlayerCount; i++)
            {
                if (trick[i] != null)
                    StartCoroutine(MoveCard(trick[i], sweepTarget, Quaternion.identity, 0.28f));
            }
            PlaySound(640f, 0.1f);
            yield return new WaitForSeconds(0.32f);

            for (int i = 0; i < PlayerCount; i++)
            {
                if (trick[i] != null && trick[i].obj != null)
                    Destroy(trick[i].obj);
            }
        }

        int bidderTeam = Team(bidderSeat);
        int defenseTeam = 1 - bidderTeam;
        int bidderTricks = (bidderTeam == 0) ? (tricksWon[0] + tricksWon[2]) : (tricksWon[1] + tricksWon[3]);
        int defenseTricks = 13 - bidderTricks;

        int ourDelta = 0;
        int theirDelta = 0;

        if (bidderTricks >= currentBid)
        {
            int points = (bidderTricks == 13) ? 16 : bidderTricks;
            teamScore[bidderTeam] += points;
            if (bidderTeam == 0) ourDelta = points; else theirDelta = points;
            SetArabicText(infoText, $"نجح الطلب! ({bidderTricks} أكلة) +{points} نقطة");
        }
        else
        {
            teamScore[bidderTeam] -= currentBid;
            teamScore[defenseTeam] += defenseTricks;
            if (bidderTeam == 0) { ourDelta = -currentBid; theirDelta = defenseTricks; }
            else { theirDelta = -currentBid; ourDelta = defenseTricks; }
            SetArabicText(infoText, $"كسر الطلب! (-{currentBid} للطالب، +{defenseTricks} للخصم)");
        }

        scoreHistory.Add(new RoundRecord
        {
            roundNumber = roundNum,
            bidderInfo = $"{currentBid} ({names[bidderSeat]})",
            ourRoundDelta = ourDelta,
            theirRoundDelta = theirDelta,
            ourTotal = teamScore[0],
            theirTotal = teamScore[1]
        });

        UpdateTopUI();
        RefreshScoreBoardText();
        scoreBoardPanel.SetActive(true);
        yield return new WaitForSeconds(3.2f);
        if (teamScore[0] < TargetScore && teamScore[1] < TargetScore)
            scoreBoardPanel.SetActive(false);
    }

    IEnumerator PlayCard(int seat, Card c)
    {
        hands[seat].Remove(c);
        trick[seat] = c;
        if (leadSuitIndex < 0) leadSuitIndex = (int)c.suit;

        if (seat != 0) RevealCard(c);

        PlaySound(440f + seat * 40f, 0.07f);
        yield return StartCoroutine(MoveCard(c, trickPos[seat], Quaternion.Euler(0, UnityEngine.Random.Range(-8f, 8f), 0), 0.25f));
        LayoutHands();
    }

    Vector3 SeatAnchorWorld(int seat)
    {
        switch (seat)
        {
            case 0: return new Vector3(0, 0.2f, -4.5f);
            case 1: return new Vector3(-6.5f, 0.2f, 0);
            case 2: return new Vector3(0, 0.2f, 4.5f);
            default: return new Vector3(6.5f, 0.2f, 0);
        }
    }

    string SuitNameArabic(Suit s)
    {
        switch (s)
        {
            case Suit.Spades: return "♠ بستوني";
            case Suit.Hearts: return "♥ كبة";
            case Suit.Diamonds: return "♦ ديناري";
            default: return "♣ سباتي";
        }
    }

    void UpdateTopUI()
    {
        int ourTricks = tricksWon[0] + tricksWon[2];
        int theirTricks = tricksWon[1] + tricksWon[3];
        SetArabicText(scoreText, $"فريقنا: {teamScore[0]}  |  الخصم: {teamScore[1]}");
        SetArabicText(trumpText, $"الطرنيب: {SuitNameArabic(trump)} ({currentBid})");
        SetArabicText(tricksText, $"الأكلات: {ourTricks} - {theirTricks}");
    }
}public class CharacterBillboard : MonoBehaviour
{
    public float height = 1.7f;
    public float scaleMultiplier = 1f;

    private Camera mainCamera;

    private void Start()
    {
        mainCamera = Camera.main;

        SpriteRenderer renderer = GetComponent<SpriteRenderer>();
        if (renderer != null && renderer.sprite != null)
        {
            float spriteHeight = renderer.sprite.bounds.size.y;
            if (spriteHeight > 0f)
            {
                float uniformScale = (height / spriteHeight) * Mathf.Max(0.01f, scaleMultiplier);
                transform.localScale = Vector3.one * uniformScale;
            }
        }
    }

    private void LateUpdate()
    {
        if (mainCamera == null)
            mainCamera = Camera.main;

        if (mainCamera == null)
            return;

        Vector3 direction = transform.position - mainCamera.transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(direction);
    }
}

public static class CardTextureGenerator
{
    public static Color GetNeonColor(int rank, Suit suit)
    {
        if (rank == 14) return new Color(0.72f, 0.55f, 0.14f);
        return (suit == Suit.Hearts || suit == Suit.Diamonds)
            ? new Color(0.78f, 0.12f, 0.16f)
            : new Color(0.10f, 0.12f, 0.18f);
    }

    public static Texture2D GenerateBackTexture()
    {
        int w = 256, h = 384;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);

        Color paper = new Color(0.96f, 0.95f, 0.92f);
        Color classicBlue = new Color(0.10f, 0.22f, 0.52f);
        Color classicRed = new Color(0.68f, 0.14f, 0.18f);
        Color goldLine = new Color(0.76f, 0.60f, 0.22f);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool outerMargin = x < 12 || x >= w - 12 || y < 12 || y >= h - 12;
                bool outerBorder = (x == 14 || x == w - 15) && y >= 14 && y <= h - 14
                                || (y == 14 || y == h - 15) && x >= 14 && x <= w - 14;
                bool innerBorder = (x == 24 || x == w - 25) && y >= 24 && y <= h - 25
                                || (y == 24 || y == h - 25) && x >= 24 && x <= w - 25;

                if (outerMargin)
                {
                    tex.SetPixel(x, y, paper);
                    continue;
                }

                int lx = (x + y) % 28;
                int ly = (x - y + 2800) % 28;
                bool lattice = lx < 3 || ly < 3;

                float nx = Mathf.Abs(x - w * 0.5f) / (w * 0.5f);
                float ny = Mathf.Abs(y - h * 0.5f) / (h * 0.5f);
                bool centerMedallion = (nx + ny) < 0.34f;

                Color c = classicBlue;
                if (lattice) c = Color.Lerp(classicBlue, paper, 0.35f);
                if (centerMedallion) c = classicRed;
                if (outerBorder || innerBorder) c = goldLine;

                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    public static Texture2D GenerateCardTexture(Suit suit, int rank)
    {
        int w = 256, h = 384;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);

        Color cardFace = new Color(0.98f, 0.97f, 0.94f);
        Color frameGray = new Color(0.75f, 0.75f, 0.78f);
        Color suitColor = (suit == Suit.Hearts || suit == Suit.Diamonds)
            ? new Color(0.78f, 0.11f, 0.15f)
            : new Color(0.11f, 0.12f, 0.16f);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool border = x < 4 || x >= w - 4 || y < 4 || y >= h - 4;
                bool innerRule = ((x == 12 || x == w - 13) && y >= 12 && y <= h - 12)
                              || ((y == 12 || y == h - 13) && x >= 12 && x <= w - 12);

                Color c = cardFace;
                if (border) c = frameGray;
                else if (innerRule) c = Color.Lerp(cardFace, suitColor, 0.22f);

                tex.SetPixel(x, y, c);
            }
        }

        string rankStr = rank == 14 ? "A" : rank == 13 ? "K" : rank == 12 ? "Q" : rank == 11 ? "J" : rank.ToString();

        DrawRankGlyph(tex, 22, h - 72, rankStr, suitColor, 2.0f);
        DrawSuitPip(tex, 38, h - 102, suit, suitColor, 15);

        DrawRankGlyph(tex, w - 54, 40, rankStr, suitColor, 2.0f);
        DrawSuitPip(tex, w - 38, 82, suit, suitColor, 15);

        if (rank >= 11)
        {
            DrawCourtFrame(tex, w / 2 - 58, h / 2 - 84, 116, 168, suitColor, cardFace);
            DrawSuitPip(tex, w / 2, h / 2 + 18, suit, suitColor, 34);
            DrawRankGlyph(tex, w / 2 - 18, h / 2 - 56, rankStr, suitColor, 3.0f);
        }
        else
        {
            DrawSuitPip(tex, w / 2, h / 2, suit, suitColor, 54);
        }

        tex.Apply();
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    static void DrawCourtFrame(Texture2D tex, int x0, int y0, int bw, int bh, Color suitColor, Color bg)
    {
        for (int y = y0; y < y0 + bh; y++)
        {
            for (int x = x0; x < x0 + bw; x++)
            {
                if (x < 0 || x >= tex.width || y < 0 || y >= tex.height) continue;
                bool edge = x < x0 + 3 || x >= x0 + bw - 3 || y < y0 + 3 || y >= y0 + bh - 3;
                Color fill = Color.Lerp(bg, suitColor, 0.08f);
                tex.SetPixel(x, y, edge ? suitColor : fill);
            }
        }
    }

    static void DrawSuitPip(Texture2D tex, int cx, int cy, Suit suit, Color col, int radius)
    {
        int r2 = radius * radius;
        for (int y = -radius; y <= radius; y++)
        {
            for (int x = -radius; x <= radius; x++)
            {
                int px = cx + x;
                int py = cy + y;
                if (px < 0 || px >= tex.width || py < 0 || py >= tex.height) continue;

                bool inside = false;
                float nx = x / (float)radius;
                float ny = y / (float)radius;

                switch (suit)
                {
                    case Suit.Diamonds:
                        inside = Mathf.Abs(nx) + Mathf.Abs(ny) <= 0.9f;
                        break;
                    case Suit.Hearts:
                        inside = (x * x + y * y <= r2 * 0.72f && ny > -0.25f)
                              || (Mathf.Abs(nx) * 0.9f - ny < 0.75f && ny <= 0.1f);
                        break;
                    case Suit.Spades:
                        inside = (x * x + y * y <= r2 * 0.72f && ny < 0.25f)
                              || (Mathf.Abs(nx) * 0.9f + ny < 0.75f && ny >= -0.1f)
                              || (Mathf.Abs(nx) < 0.16f && ny < -0.55f);
                        break;
                    default:
                        float d1 = (nx * nx) + ((ny - 0.35f) * (ny - 0.35f));
                        float d2 = ((nx + 0.38f) * (nx + 0.38f)) + ((ny + 0.12f) * (ny + 0.12f));
                        float d3 = ((nx - 0.38f) * (nx - 0.38f)) + ((ny + 0.12f) * (ny + 0.12f));
                        inside = d1 < 0.14f || d2 < 0.14f || d3 < 0.14f || (Mathf.Abs(nx) < 0.15f && ny < -0.1f && ny > -0.75f);
                        break;
                }

                if (inside) tex.SetPixel(px, py, col);
            }
        }
    }

    static void DrawRankGlyph(Texture2D tex, int x0, int y0, string text, Color col, float scale)
    {
        int stepX = Mathf.RoundToInt(14 * scale);
        int cellW = Mathf.RoundToInt(10 * scale);
        int cellH = Mathf.RoundToInt(16 * scale);

        for (int i = 0; i < text.Length; i++)
        {
            int bx = x0 + i * stepX;
            for (int y = 0; y < cellH; y++)
            {
                for (int x = 0; x < cellW; x++)
                {
                    int px = bx + x;
                    int py = y0 + y;
                    if (px < 0 || px >= tex.width || py < 0 || py >= tex.height) continue;

                    bool edge = x < 2 || x >= cellW - 2 || y < 2 || y >= cellH - 2 || y == cellH / 2;
                    if (edge) tex.SetPixel(px, py, Color.Lerp(tex.GetPixel(px, py), col, 0.85f));
                }
            }
        }
    }
}

public static class ArabicFixer
{
    private struct GlyphForms
    {
        public char isolated, initial, medial, final;
        public bool connectsNext;

        public GlyphForms(char iso, char ini, char med, char fin, bool next)
        {
            isolated = iso;
            initial = ini;
            medial = med;
            final = fin;
            connectsNext = next;
        }
    }

    private static readonly Dictionary<char, GlyphForms> Forms = new Dictionary<char, GlyphForms>
    {
        { '\u0621', new GlyphForms('\uFE80', '\uFE80', '\uFE80', '\uFE80', false) },
        { '\u0622', new GlyphForms('\uFE81', '\uFE81', '\uFE82', '\uFE82', false) },
        { '\u0623', new GlyphForms('\uFE83', '\uFE83', '\uFE84', '\uFE84', false) },
        { '\u0624', new GlyphForms('\uFE85', '\uFE85', '\uFE86', '\uFE86', false) },
        { '\u0625', new GlyphForms('\uFE87', '\uFE87', '\uFE88', '\uFE88', false) },
        { '\u0626', new GlyphForms('\uFE89', '\uFE8B', '\uFE8C', '\uFE8A', true)  },
        { '\u0627', new GlyphForms('\uFE8D', '\uFE8D', '\uFE8E', '\uFE8E', false) },
        { '\u0628', new GlyphForms('\uFE8F', '\uFE91', '\uFE92', '\uFE90', true)  },
        { '\u0629', new GlyphForms('\uFE93', '\uFE93', '\uFE94', '\uFE94', false) },
        { '\u062A', new GlyphForms('\uFE95', '\uFE97', '\uFE98', '\uFE96', true)  },
        { '\u062B', new GlyphForms('\uFE99', '\uFE9B', '\uFE9C', '\uFE9A', true)  },
        { '\u062C', new GlyphForms('\uFE9D', '\uFE9F', '\uFEA0', '\uFE9E', true)  },
        { '\u062D', new GlyphForms('\uFEA1', '\uFEA3', '\uFEA4', '\uFEA2', true)  },
        { '\u062E', new GlyphForms('\uFEA5', '\uFEA7', '\uFEA8', '\uFEA6', true)  },
        { '\u062F', new GlyphForms('\uFEA9', '\uFEA9', '\uFEAA', '\uFEAA', false) },
        { '\u0630', new GlyphForms('\uFEAB', '\uFEAB', '\uFEAC', '\uFEAC', false) },
        { '\u0631', new GlyphForms('\uFEAD', '\uFEAD', '\uFEAE', '\uFEAE', false) },
        { '\u0632', new GlyphForms('\uFEAF', '\uFEAF', '\uFEB0', '\uFEB0', false) },
        { '\u0633', new GlyphForms('\uFEB1', '\uFEB3', '\uFEB4', '\uFEB2', true)  },
        { '\u0634', new GlyphForms('\uFEB5', '\uFEB7', '\uFEB8', '\uFEB6', true)  },
        { '\u0635', new GlyphForms('\uFEB9', '\uFEBB', '\uFEBC', '\uFEBA', true)  },
        { '\u0636', new GlyphForms('\uFEBD', '\uFEBF', '\uFEC0', '\uFEBE', true)  },
        { '\u0637', new GlyphForms('\uFEC1', '\uFEC3', '\uFEC4', '\uFEC2', true)  },
        { '\u0638', new GlyphForms('\uFEC5', '\uFEC7', '\uFEC8', '\uFEC6', true)  },
        { '\u0639', new GlyphForms('\uFEC9', '\uFECB', '\uFECC', '\uFECA', true)  },
        { '\u063A', new GlyphForms('\uFECD', '\uFECF', '\uFED0', '\uFECE', true)  },
        { '\u0641', new GlyphForms('\uFED1', '\uFED3', '\uFED4', '\uFED2', true)  },
        { '\u0642', new GlyphForms('\uFED5', '\uFED7', '\uFED8', '\uFED6', true)  },
        { '\u0643', new GlyphForms('\uFED9', '\uFEDB', '\uFEDC', '\uFEDA', true)  },
        { '\u0644', new GlyphForms('\uFEDD', '\uFEDF', '\uFEE0', '\uFEDE', true)  },
        { '\u0645', new GlyphForms('\uFEE1', '\uFEE3', '\uFEE4', '\uFEE2', true)  },
        { '\u0646', new GlyphForms('\uFEE5', '\uFEE7', '\uFEE8', '\uFEE6', true)  },
        { '\u0647', new GlyphForms('\uFEE9', '\uFEEB', '\uFEEC', '\uFEEA', true)  },
        { '\u0648', new GlyphForms('\uFEED', '\uFEED', '\uFEEE', '\uFEEE', false) },
        { '\u0649', new GlyphForms('\uFEEF', '\uFEEF', '\uFEF0', '\uFEF0', false) },
        { '\u064A', new GlyphForms('\uFEF1', '\uFEF3', '\uFEF4', '\uFEF2', true)  },
    };

    static bool IsDiacritic(char c) => (c >= '\u064B' && c <= '\u065F') || c == '\u0670';
    static bool CanConnectPrev(char c) => Forms.TryGetValue(c, out var f) && f.connectsNext;
    static bool IsArabicLetter(char c) => Forms.ContainsKey(c);

    public static string Fix(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        string[] lines = input.Split('\n');
        for (int l = 0; l < lines.Length; l++)
            lines[l] = ShapeLineVisual(lines[l]);

        return string.Join("\n", lines);
    }

    static string ShapeLineVisual(string line)
    {
        if (string.IsNullOrEmpty(line)) return line;

        List<char> chars = new List<char>(line.Length);
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (!IsDiacritic(c)) chars.Add(c);
        }

        int n = chars.Count;
        List<char> shaped = new List<char>(n);

        for (int i = 0; i < n; i++)
        {
            char curr = chars[i];
            if (!Forms.TryGetValue(curr, out GlyphForms info))
            {
                shaped.Add(curr);
                continue;
            }

            int prevIdx = i - 1;
            while (prevIdx >= 0 && chars[prevIdx] == '\u0640') prevIdx--;
            bool prevConnects = prevIdx >= 0 && CanConnectPrev(chars[prevIdx]);

            int nextIdx = i + 1;
            while (nextIdx < n && chars[nextIdx] == '\u0640') nextIdx++;
            bool nextConnects = nextIdx < n && IsArabicLetter(chars[nextIdx]);

            char outChar;
            if (prevConnects && nextConnects && info.connectsNext) outChar = info.medial;
            else if (prevConnects) outChar = info.final;
            else if (nextConnects && info.connectsNext) outChar = info.initial;
            else outChar = info.isolated;

            shaped.Add(outChar);
        }

        StringBuilder result = new StringBuilder(shaped.Count);
        int idx = 0;
        while (idx < shaped.Count)
        {
            if (char.IsLetterOrDigit(shaped[idx]) && shaped[idx] < 0x0600)
            {
                int start = idx;
                while (idx < shaped.Count && (char.IsLetterOrDigit(shaped[idx]) || shaped[idx] == '+' || shaped[idx] == '-' || shaped[idx] == '.') && shaped[idx] < 0x0600)
                    idx++;
                result.Insert(0, shaped.GetRange(start, idx - start).ToArray());
            }
            else
            {
                result.Insert(0, shaped[idx]);
                idx++;
            }
        }

        return result.ToString();
    }
}