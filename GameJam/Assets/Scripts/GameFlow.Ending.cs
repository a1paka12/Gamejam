using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

// 시작·마지막 뉴스, 창구 앞 안내문, 판정, 요약, 반전, 제안. 대본 1·3~8절, 문구는 확정 규칙.
public partial class GameFlow
{
    // 심사 단말이 아닌 화면(뉴스, 안내, 결말). withSubtitle이면 HUD 바탕(격자·꺾쇠)과 원형 표식·심사관 말.
    // center면 말이 화면 가운데(긴 선 위), 아니면 아래(원형 표식 옆).
    void NewPlainScreen(bool withSubtitle, bool center = false)
    {
        NewScreen();
        if (!withSubtitle) return;
        BuildHudBase(false);
        BuildEmblem();
        BuildSpeech(center ? SpeechAt.Center : SpeechAt.Bottom);
    }

    // 한 줄 칸에 맞춰 글자를 줄이는 글. 폭이 모자라도 두 줄로 넘쳐 아래와 겹치지 않게.
    Text MakeFitText(Transform parent, string s, int size, Color c, float x, float y, float w, float h)
    {
        var t = MakeText(parent, s, size, c, TextAnchor.MiddleLeft);
        Place(t.rectTransform, x, y, w, h);
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = Mathf.Min(16, size);
        t.resizeTextMaxSize = size;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        return t;
    }

    // ---------- 오프닝 ("로봇이 아닙니다" 확인 상자를 뒤집은 화면) ----------
    // 시안 art-source/ui-ref/opening_03_dark_black_unchecked.png(검은 판). 1920x1080.
    //  바탕 #0A0A0A(주사선 없음. 시안 검은 판은 거의 순검정), 가장자리 안쪽 테두리와 각 변 가운데 눈금.
    //  체크 상자(x 531~655, y 474~598, 미색 외곽선 6), 상자 바깥 네 모서리에 붉은 꺾쇠, 상자 왼쪽에 붉은 점.
    //  상자 오른쪽에 제목 "I am Not Human"(굵은 산세리프 108)과 그 아래 "인간이 아닙니다."(Neo둥근모 32, 자간 넓게).
    // 상자를 누르거나 Enter·Space: 체크 표시가 선으로 그어지고(0.25초) 꺾쇠가 한 번 조여진 뒤, 0.6초쯤 뒤 검게 넘어간다.
    static readonly Color OpeningBg = new Color32(0x0A, 0x0A, 0x0A, 0xFF);
    static readonly Color OpeningInk = new Color32(0xE8, 0xE4, 0xDC, 0xFF);
    static readonly Color OpeningRed = new Color32(0xD2, 0x40, 0x40, 0xFF);
    static readonly Color OpeningEdge = new Color32(0x3A, 0x3A, 0x3A, 0xFF);
    const float OpenBoxX = 531f, OpenBoxY = 474f, OpenBoxS = 124f;
    const string OpeningTitle = "I am Not Human";
    const string OpeningSub = "인간이 아닙니다.";

    IEnumerator OpeningScreen()
    {
        NewScreen();

        var bg = NewRect("OpeningBg", screen);
        Stretch(bg);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = OpeningBg;
        bgImg.raycastTarget = false;
        Bleed(bg, true, true, true, true);
        // 3D 배경(창구 너머 드론)이 있으면 바탕을 비운다(OpeningBackdropAlpha). 제목 뒤에는 아주 옅은 어두운 띠.
        var bandRt = NewRect("TitleShade", screen);
        PlaceCenter(bandRt, 1010f, 530f, 1700f, 520f);
        var band = bandRt.gameObject.AddComponent<RawImage>();
        band.texture = RadialTexture();
        band.raycastTarget = false;
        float backdrop = -1f;
        void ApplyBackdrop()
        {
            float a = Mathf.Clamp01(OpeningBackdropAlpha);
            if (Mathf.Approximately(a, backdrop)) return;
            backdrop = a;
            bgImg.color = Clear(OpeningBg, a);
            band.color = Clear(Color.black, 0.45f * (1f - a));
            SetBackgroundAlpha(a);
        }
        ApplyBackdrop();
        // 가장자리 테두리와 각 변 가운데 눈금.
        var edge = NewRect("Edge", screen);
        Place(edge, 18f, 20f, 1884f, 1040f);
        var ef = edge.gameObject.AddComponent<HudFrame>();
        ef.raycastTarget = false;
        ef.FillColor = Clear(Color.black, 0f);
        ef.EdgeColor = OpeningEdge;
        ef.EdgeWidth = LineW;
        MakeHudLine(screen, OpeningEdge, 1f, new Vector2(960f, 12f), new Vector2(960f, 36f));
        MakeHudLine(screen, OpeningEdge, 1f, new Vector2(960f, 1044f), new Vector2(960f, 1068f));
        MakeHudLine(screen, OpeningEdge, 1f, new Vector2(8f, 540f), new Vector2(32f, 540f));
        MakeHudLine(screen, OpeningEdge, 1f, new Vector2(1888f, 540f), new Vector2(1912f, 540f));

        // 붉은 점(왼쪽)과 그 빛.
        var glowRt = NewRect("DotGlow", screen);
        PlaceCenter(glowRt, 485f, 535f, 40f, 40f);
        var glow = glowRt.gameObject.AddComponent<RawImage>();
        glow.texture = RadialTexture();
        glow.raycastTarget = false;
        var dot = MakeBox(screen, OpeningRed);
        Place(dot.rectTransform, 481f, 531f, 8f, 8f);

        // 꺾쇠 네 개(상자 바깥 16).
        var brackets = new HudLine[4];
        for (int i = 0; i < 4; i++) brackets[i] = MakeHudLine(screen, OpeningRed, 2f);
        void SetBrackets(float inset)
        {
            float l = OpenBoxX - 16f + inset, t = OpenBoxY - 16f + inset;
            float r = OpenBoxX + OpenBoxS + 14f - inset, b = OpenBoxY + OpenBoxS + 14f - inset;
            const float a = 18f;
            brackets[0].SetPoints(new Vector2(l, t + a), new Vector2(l, t), new Vector2(l + a, t));
            brackets[1].SetPoints(new Vector2(r - a, t), new Vector2(r, t), new Vector2(r, t + a));
            brackets[2].SetPoints(new Vector2(l, b - a), new Vector2(l, b), new Vector2(l + a, b));
            brackets[3].SetPoints(new Vector2(r - a, b), new Vector2(r, b), new Vector2(r, b - a));
        }
        SetBrackets(0f);

        // 체크 상자. 버튼이라 마우스·Enter·자동 둘러보기가 누를 수 있다(글자 없음).
        var boxRt = NewRect("Button", screen);
        Place(boxRt, OpenBoxX, OpenBoxY, OpenBoxS, OpenBoxS);
        var box = boxRt.gameObject.AddComponent<HudFrame>();
        box.FillColor = Clear(OpeningInk, 0f);
        box.EdgeColor = OpeningInk;
        box.EdgeWidth = 6f;
        var boxButton = boxRt.gameObject.AddComponent<Button>();
        boxButton.targetGraphic = box;
        boxButton.transition = Selectable.Transition.None;
        boxButton.navigation = new Navigation { mode = Navigation.Mode.None };
        bool hover = false;
        AddPointerEvent(boxRt.gameObject, UnityEngine.EventSystems.EventTriggerType.PointerEnter, () => hover = true);
        AddPointerEvent(boxRt.gameObject, UnityEngine.EventSystems.EventTriggerType.PointerExit, () => hover = false);
        var check = MakeHudLine(boxRt, OpeningInk, 6f, new Vector2(26f, 61f), new Vector2(53f, 86f), new Vector2(98f, 37f));
        check.Progress = 0f;

        // 제목과 아랫줄. 아랫줄은 글자마다 따로 놓아 자간을 넓힌다(uGUI Text에는 자간 설정이 없다).
        var title = MakeText(screen, OpeningTitle, 108, OpeningInk, TextAnchor.MiddleLeft, TextRole.Display);
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        title.lineSpacing = 1f;
        Place(title.rectTransform, 700f, 448f, 900f, 120f);
        float cx = 706f;
        foreach (char ch in OpeningSub)
        {
            var c = MakeText(screen, ch.ToString(), SizeBody, OpeningInk, TextAnchor.MiddleLeft);
            c.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(c.rectTransform, cx, 564f, 64f, 40f);
            cx += Mathf.Ceil(c.preferredWidth) + 6f;
        }

        bool go = false;
        float armAt = Time.unscaledTime + FlowTuning.ButtonArmSec;
        boxButton.onClick.AddListener(() => { if (Time.unscaledTime >= armAt) go = true; });
        boxButton.onClick.AddListener(DeselectUi);
        primaryButton = boxButton; // Enter

        float t0 = Time.unscaledTime;
        float checkedAt = -1f;
        float hoverK = 0f;
        while (true)
        {
            float now = Time.unscaledTime;
            ApplyBackdrop();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (!go && checkedAt < 0f && kb != null && kb.spaceKey.wasPressedThisFrame && now >= armAt) go = true;
            if (go && checkedAt < 0f)
            {
                checkedAt = now;
                boxButton.interactable = false;
                primaryButton = null;
                Debug.Log("[GameFlow] 오프닝: 상자 체크");
            }

            // 붉은 점은 느리게 깜박이고, 꺾쇠는 아주 조금 조였다 풀린다. 체크하면 한 번 크게 조여진다.
            float blink = 0.5f + 0.5f * Mathf.Cos((now - t0) * Mathf.PI * 2f / 1.8f);
            dot.color = Clear(OpeningRed, Mathf.Lerp(0.3f, 1f, blink));
            glow.color = Clear(OpeningRed, 0.15f * blink); // 선형 합성이라 낮게
            float inset = 1.5f - 1.5f * Mathf.Cos((now - t0) * Mathf.PI * 2f / 2.6f);
            hoverK = Mathf.Lerp(hoverK, hover && checkedAt < 0f ? 1f : 0f, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f));
            box.FillColor = Clear(OpeningInk, 0.02f * hoverK);
            if (checkedAt >= 0f)
            {
                float e = now - checkedAt;
                check.Progress = EaseOutCubic(e / 0.25f);
                float sq = e < 0.18f ? EaseOutCubic(e / 0.18f) : 1f - EaseInOutCubic((e - 0.18f) / 0.35f);
                inset = Mathf.Lerp(inset, 8f, Mathf.Clamp01(sq));
                if (e >= 0.25f + 0.6f) break;
            }
            SetBrackets(Mathf.Round(inset * 2f) * 0.5f);
            yield return null;
        }

        // 검게 넘어간다.
        var g = screenGroup;
        if (g != null)
        {
            g.blocksRaycasts = false;
            float from = g.alpha, t = 0f;
            while (t < 0.45f && g != null)
            {
                t += Time.unscaledDeltaTime;
                g.alpha = from * (1f - EaseInOutCubic(t / 0.45f));
                yield return null;
            }
        }
        yield return new WaitForSeconds(0.2f);
    }

    // ---------- 뉴스 (시작·마지막 같은 틀) ----------
    // TV 뉴스 문법. 뒤: 스튜디오·앵커 반복 영상(Resources/Video/news_loop), 없으면 정지 그림(news_still), 없으면 바탕.
    // 영상의 오른쪽 위 어깨걸이 그림 칸(가로 65~95%, 세로 12~48%)에는 UI를 두지 않는다.
    //  왼쪽 위: 방송 표시(붉은 점 + 채널 꼬리표).
    //  아래 3분의 1: 위 줄 = 꼬리표 칸("저녁 뉴스") | 헤드라인(굵게 48, 짙은 반투명 판). 왼쪽에서 밀려 들어오며 감속.
    //               아래 줄 = 가는 띠에 나머지 문장(본문 두 줄, 인터뷰). 찍히는 동안은 고정, 다 찍힌 뒤 오른쪽에서
    //               왼쪽으로 천천히 흐른다.
    //  오른쪽 아래: 버튼.
    // lines: 헤드라인, 본문 1, 본문 2, 인터뷰 자막
    const float NewsHeadY = 760f, NewsHeadH = 88f, NewsTickY = 848f, NewsTickH = 52f;
    const float NewsPadX = 40f, NewsW = 1840f, NewsTagW = 168f;

    // 뉴스 화면. 구운 영상(자막 띠까지 영상에 들어 있음)과 실시간 띠(뒤에 스튜디오 영상, 위에 Unity 글자) 둘 다 살려 두고
    // NewsMode로 고른다. 구운 영상을 고른 판에서 클립이 없거나 재생 오류가 나면 그 자리에서 실시간 띠로 넘어간다.
    IEnumerator NewsScreen(string[] lines, bool final)
    {
        string set = ReferenceEquals(lines, Script.NewsYes) ? "yes" : ReferenceEquals(lines, Script.NewsNo) ? "no" : "start";
        Texture2D setStill = LoadSafe<Texture2D>("Video/news_" + set + "_still");
        // 개발자 방(월드 고리). 들어가기·다가가기·나가기는 판마다 한 번만(구운 영상이 실패해 실시간 띠로 넘어가도).
        var room = new NewsRoom { Use = NewsEnter != null || NewsApproach != null || NewsLeave != null };
        bool done = false;
        if (NewsBakedMode())
        {
            var intro = LoadSafe<VideoClip>("Video/news_" + set + "_intro");
            var hold = LoadSafe<VideoClip>("Video/news_" + set + "_hold");
            if (intro != null && hold != null)
            {
                var result = new BakedResult();
                yield return BakedNewsScreen(set, intro, hold, setStill, final, result, room);
                done = result.Done;
                if (!done)
                {
                    Debug.Log("[GameFlow] 뉴스 " + set + ": 구운 영상 재생 실패, 실시간 띠로 넘어갑니다.");
                    yield return LiveNewsScreen(lines, final, set, setStill, false, room);
                    done = true;
                }
            }
            else Debug.Log("[GameFlow] 뉴스 " + set + ": 구운 영상 클립이 없어 실시간 띠로 넘어갑니다.");
        }
        if (!done) yield return LiveNewsScreen(lines, final, set, null, true, room);
        yield return NewsRoomLeave(room, final);
    }

    // ---------- 개발자 방(월드 고리) ----------
    class NewsRoom { public bool Use, Entered, Approached, Revealed; }
    bool newsHidden; // 뉴스 화면을 숨긴 채 방을 보여 주는 중(ScreenIn이 본다)

    // 1. 화면은 만들어 두되 숨기고(알파 0, 입력 없음, 바탕 비움) 방에 앉은 시점으로 들어간다.
    IEnumerator NewsRoomEnter(NewsRoom room, bool final)
    {
        if (!room.Use || room.Revealed) return Empty();
        newsHidden = true;
        if (screenGroup != null) { screenGroup.alpha = 0f; screenGroup.blocksRaycasts = false; }
        SetBackgroundAlpha(0f);
        if (room.Entered) return Empty();
        room.Entered = true;
        return RunNewsHook(() => NewsEnter != null ? NewsEnter(final) : null, "NewsEnter");
    }

    // 3·4. 모니터 속 뉴스를 NewsRoomHold 동안 보고, 모니터로 다가간다. 5. 그 뒤 화면을 0.25초에 걸쳐 켠다.
    IEnumerator NewsRoomApproach(NewsRoom room)
    {
        if (room.Use && !room.Approached)
        {
            room.Approached = true;
            float until = Time.unscaledTime + FlowTuning.NewsRoomHold;
            while (Time.unscaledTime < until) yield return null;
            yield return RunNewsHook(() => NewsApproach != null ? NewsApproach() : null, "NewsApproach");
        }
        room.Revealed = true;
        if (newsHidden)
        {
            newsHidden = false; // ScreenIn이 여기서부터 0.25초에 걸쳐 켠다
            SetBackgroundAlpha(1f);
        }
    }

    // 7. 화면을 0.18초에 끄고 뒤로 빠지며 암전(월드). 모니터에는 마지막까지 영상이 나오다가 놓기 직전 null을 건넨다.
    IEnumerator NewsRoomLeave(NewsRoom room, bool final)
    {
        if (!room.Use) yield break;
        if (NewsLeave != null)
        {
            var g = screenGroup;
            float t = 0f, dur = Mathf.Max(0.01f, FlowTuning.ScreenOutSec);
            if (g != null) g.blocksRaycasts = false;
            while (t < dur && g != null)
            {
                t += Time.unscaledDeltaTime;
                g.alpha = 1f - EaseOutCubic(t / dur);
                yield return null;
            }
            SetBackgroundAlpha(0f);
            yield return RunNewsHook(() => NewsLeave(final), "NewsLeave");
        }
        FeedNews(null);
    }

    void FeedNews(Texture tex)
    {
        if (NewsFeedReady == null) return;
        try { NewsFeedReady(tex); }
        catch (Exception e) { Debug.LogException(e); }
    }

    // 월드 고리를 돈다. 고리를 만들 때나 도는 중에 예외가 나거나 10초가 넘으면 건너뛴다(자동 둘러보기가 막히지 않게).
    IEnumerator RunNewsHook(Func<IEnumerator> make, string name)
    {
        IEnumerator routine = null;
        try { routine = make(); }
        catch (Exception e) { Debug.LogException(e); }
        if (routine == null) yield break;
        float limit = Time.unscaledTime + 10f;
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        while (stack.Count > 0)
        {
            if (Time.unscaledTime > limit)
            {
                Debug.LogWarning("[GameFlow] " + name + "이(가) 10초 안에 돌아오지 않아 건너뜁니다.");
                yield break;
            }
            var top = stack.Peek();
            object current;
            try
            {
                if (!top.MoveNext()) { stack.Pop(); continue; }
                current = top.Current;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                yield break;
            }
            if (current is IEnumerator nested) { stack.Push(nested); continue; }
            yield return current;
        }
    }

    // 구운 영상을 쓰는가. GameConfig.NewsBaked, 에디터에서는 EditorPrefs "News.Mode"(0 실시간, 1 구운 영상)가 덮어쓴다.
    static bool NewsBakedMode()
    {
        bool baked = GameConfig.NewsBaked;
#if UNITY_EDITOR
        int mode = UnityEditor.EditorPrefs.GetInt("News.Mode", -1);
        if (mode == 0) baked = false;
        else if (mode == 1) baked = true;
#endif
        return baked;
    }

    static T LoadSafe<T>(string path) where T : UnityEngine.Object
    {
        try { return Resources.Load<T>(path); }
        catch (Exception e)
        {
            Debug.LogException(e);
            return null;
        }
    }

    class BakedResult { public bool Done; }

    // 구운 영상: 도입(한 번) → 유지(반복). 글자·띠는 영상에 들어 있어 Unity는 그리지 않는다.
    //  - 두 클립을 화면이 뜨기 전에 미리 준비(Prepare)한다. 도입의 첫 프레임이 나오면 그 텍스처로 바꾼다(그 전에는 바탕,
    //    0.5초가 넘으면 정지 그림).
    //  - 도입이 끝나면(loopPointReached) 이미 준비된 유지를 재생하고, 유지의 첫 프레임이 frameReady로 나온 뒤에야
    //    화면 텍스처를 바꾼다. 그동안 화면은 도입의 마지막 프레임(도입 쪽 텍스처)을 그대로 보여 검은 프레임이 끼지 않는다.
    //  - [계속]은 도입이 끝날 때 나타난다. 도입 중 키나 클릭이 들어오면 버튼만 먼저 띄운다(영상은 계속).
    //  - 오류가 오면 result.Done = false로 돌아가고, 부른 쪽이 실시간 띠로 넘어간다.
    IEnumerator BakedNewsScreen(string set, VideoClip intro, VideoClip hold, Texture2D still, bool final, BakedResult result,
        NewsRoom room)
    {
        NewPlainScreen(false);
        var raw = MakeNewsPicture();
        raw.enabled = false;
        yield return NewsRoomEnter(room, final);

        bool failed = false;
        var introTex = MakeNewsTexture("NewsIntro");
        var holdTex = MakeNewsTexture("NewsHold");
        var pIntro = MakeNewsPlayer(raw.transform.parent, "NewsIntroPlayer", intro, introTex, false, () => failed = true);
        var pHold = MakeNewsPlayer(raw.transform.parent, "NewsHoldPlayer", hold, holdTex, true, () => failed = true);
        // 유지는 도입의 첫 프레임이 나온 뒤에 준비한다(둘을 한꺼번에 열면 도입 첫 프레임이 몇 초씩 늦어진 적이 있다).
        pIntro.Prepare();
        Debug.Log("[GameFlow] 뉴스 " + set + ": 구운 영상 (도입 " + intro.length.ToString("0.0") + "초, 유지 " +
                  hold.length.ToString("0.0") + "초)");

        // 도입이 준비될 때까지. 0.5초가 넘으면 정지 그림을 먼저 띄운다. 6초 안에 안 되면 실패로 본다.
        float t0 = Time.unscaledTime;
        while (!pIntro.isPrepared && !failed)
        {
            float waited = Time.unscaledTime - t0;
            if (waited > 0.5f && still != null && !raw.enabled)
            {
                raw.texture = still;
                raw.enabled = true;
            }
            if (waited > 6f) { failed = true; break; }
            yield return null;
        }
        if (failed) { result.Done = false; yield break; }

        bool introShown = false, introEnded = false, holdShown = false;
        pIntro.sendFrameReadyEvents = true;
        pIntro.frameReady += (p, frame) =>
        {
            if (introShown) return;
            introShown = true;
            if (raw != null) { raw.texture = introTex; raw.enabled = true; }
            p.sendFrameReadyEvents = false;
            FeedNews(introTex);
            if (pHold != null && !pHold.isPrepared) pHold.Prepare();
        };
        pIntro.loopPointReached += p => introEnded = true;
        pHold.frameReady += (p, frame) =>
        {
            if (holdShown) return;
            holdShown = true;
            if (raw != null) { raw.texture = holdTex; raw.enabled = true; }
            p.sendFrameReadyEvents = false;
            FeedNews(holdTex);
        };
        pIntro.Play();
        // 영상이 느리게 돌아도(약한 그래픽 카드 등) 도입 길이 + 2초가 지나면 버튼은 띄운다.
        float buttonAt = Time.unscaledTime + (float)intro.length + 2f;
        // 도입 → 유지 전환은 방·다가가기 중에도 돌도록 따로 돈다.
        StartCoroutine(BakedHoldSwitch(pIntro, pHold, () => introEnded, () => holdShown));

        // 모니터에 첫 프레임이 뜬 뒤에 방에서 보는 시간을 센다(빈 모니터로 다가가지 않게). 4초 안에 안 뜨면 정지 그림을 띄우고 간다.
        float firstBy = Time.unscaledTime + 4f;
        while (!introShown && !failed && Time.unscaledTime < firstBy) yield return null;
        if (failed) { result.Done = false; yield break; }
        if (!introShown)
        {
            Debug.LogWarning("[GameFlow] 뉴스 " + set + ": 도입 첫 프레임이 4초 안에 오지 않아 정지 그림으로 먼저 갑니다.");
            if (still != null)
            {
                if (raw != null && raw.texture != introTex) { raw.texture = still; raw.enabled = true; }
                FeedNews(still);
            }
        }

        // 방에서 모니터 속 뉴스를 보고 다가간 뒤 화면을 켠다(같은 영상이 이어지므로 다시 틀지 않는다).
        yield return NewsRoomApproach(room);

        bool next = false;
        Button button = null;
        void ShowButton()
        {
            if (button != null) return;
            button = MakeNewsButton(final ? Script.Restart : "계속", () => next = true);
        }

        while (!next)
        {
            if (failed) { result.Done = false; yield break; }
            if (button == null && (introEnded || AnyPress() || Time.unscaledTime >= buttonAt)) ShowButton();
            yield return null;
        }
        result.Done = true;
    }

    // 도입이 끝나면 유지를 재생하고, 유지의 첫 프레임이 나온 뒤에야 도입을 멈춘다(그 전까지 화면은 도입의 마지막 프레임).
    static IEnumerator BakedHoldSwitch(VideoPlayer pIntro, VideoPlayer pHold, Func<bool> introEnded, Func<bool> holdShown)
    {
        while (pIntro != null && pHold != null && !introEnded()) yield return null;
        if (pIntro == null || pHold == null) yield break;
        pHold.sendFrameReadyEvents = true;
        pHold.Play();
        while (pIntro != null && pHold != null && !holdShown()) yield return null;
        if (pIntro != null && pIntro.isPlaying) pIntro.Stop();
    }

    static bool AnyPress()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        var mouse = UnityEngine.InputSystem.Mouse.current;
        return (kb != null && kb.anyKey.wasPressedThisFrame) ||
               (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame));
    }

    // 영상 위에서도 읽히게 반투명 판을 깐 버튼(오른쪽 아래). 계속은 >>(왼쪽에 작은 글씨 "계속"), 다시 시작은 글자 버튼.
    Button MakeNewsButton(string label, Action onClick)
    {
        bool restart = label == Script.Restart;
        var b = restart ? MakePrimaryButton(screen, label, onClick) : MakeArrowButton(screen, label, onClick);
        var brt = (RectTransform)b.transform;
        float x = brt.anchoredPosition.x, y = -brt.anchoredPosition.y, w = brt.sizeDelta.x, h = brt.sizeDelta.y;
        float left = restart ? x - 16f : x - 216f;
        var plate = MakeFrame(screen, left, y - 16f, x + w + 16f - left, h + 32f, Clear(BgColor, 0.85f), Clear(MaskColor, 0f), 0f);
        plate.name = "ButtonPlate";
        plate.transform.SetSiblingIndex(brt.GetSiblingIndex()); // 버튼 뒤에 깐다
        var g = plate.gameObject.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        StartCoroutine(FadeIn(g, FlowTuning.ButtonInSec));
        return b;
    }

    // 실시간 띠: 뒤에 스튜디오 영상(news_loop, 없으면 news_still 또는 still), 위에 Unity 띠와 글자.
    // allowVideo가 false면(구운 영상이 오류로 실패한 판) 영상을 다시 틀지 않고 정지 그림만 쓴다.
    IEnumerator LiveNewsScreen(string[] lines, bool final, string set, Texture2D still, bool allowVideo, NewsRoom room)
    {
        NewPlainScreen(false);
        yield return NewsRoomEnter(room, final);
        BuildNewsBackdrop(still, allowVideo);
        Debug.Log("[GameFlow] 뉴스 " + set + ": 실시간 띠" + (allowVideo ? "" : " (정지 그림)"));

        // 방송 표시: 붉은 점과 채널 꼬리표(바탕 판 위).
        var bug = BuildPanel("OnAir", screen, NewsPadX, 36f, 112f, 40f, Clear(BgColor, 0.7f));
        var dot = NewRect("Dot", bug);
        Place(dot, 16f, 14f, 12f, 12f);
        var dotImg = dot.gameObject.AddComponent<RawImage>();
        dotImg.texture = DotTexture();
        dotImg.color = AlertColor;
        dotImg.raycastTarget = false;
        var channel = MakeText(bug, Script.NewsChannel, 20, TextColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(channel.rectTransform, 40f, 0f, 64f, 40f);

        // 위 줄: 꼬리표 칸(밝은 칸에 바탕색 글자) | 헤드라인 판.
        var head = NewRect("NewsHead", screen);
        Place(head, 0f, NewsHeadY, StageW, NewsHeadH);
        var tag = MakeBox(head, TextColor);
        Place(tag.rectTransform, NewsPadX, 0f, NewsTagW, NewsHeadH);
        var tagText = MakeText(tag.rectTransform, Script.NewsLabel, 20, BgColor, TextAnchor.MiddleCenter, TextRole.Mono);
        Stretch(tagText.rectTransform);
        var headPanel = MakeBox(head, Clear(BgColor, 0.88f));
        Place(headPanel.rectTransform, NewsPadX + NewsTagW, 0f, NewsW - NewsTagW, NewsHeadH);
        var headline = MakeText(headPanel.rectTransform, "", 48, TextColor, TextAnchor.MiddleLeft, TextRole.Bold);
        Place(headline.rectTransform, 32f, 0f, NewsW - NewsTagW - 64f, NewsHeadH);

        // 아래 줄: 가는 띠(넘치는 글은 잘라 보인다).
        var tick = NewRect("NewsTicker", screen);
        Place(tick, NewsPadX, NewsTickY, NewsW, NewsTickH);
        var tickBg = tick.gameObject.AddComponent<Image>();
        tickBg.color = Clear(PanelColor, 0.94f);
        tickBg.raycastTarget = false;
        tick.gameObject.AddComponent<RectMask2D>();
        Line(tick, 0f, 0f, NewsW, true);
        var who = MakeText(tick, "", 18, FaintColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(who.rectTransform, 32f, 0f, 120f, NewsTickH);
        var flow = MakeText(tick, "", 26, TextColor, TextAnchor.MiddleLeft);
        flow.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(flow.rectTransform, 32f, 0f, NewsW - 64f, NewsTickH);

        // 방에서 모니터 속 뉴스를 보고 다가간 뒤 화면을 켠다. 띠와 글자는 여기서부터 들어온다.
        yield return NewsRoomApproach(room);
        StartCoroutine(SlideIn(head, 0.55f));
        StartCoroutine(SlideIn(tick, 0.7f));

        string L(int i) => lines != null && i < lines.Length ? lines[i] : "";

        // 줄이 뜨는 순서와 간격은 시작과 마지막이 같다(아래 줄은 같은 자리에 차례로 찍힌다).
        yield return TypeText(headline, L(0));
        yield return new WaitForSeconds(0.8f);
        yield return TypeText(flow, L(1));
        yield return new WaitForSeconds(0.4f);
        yield return TypeText(flow, L(2));
        yield return new WaitForSeconds(0.8f);
        who.text = Script.NewsAnonymous;
        Place(flow.rectTransform, 32f + Mathf.Ceil(who.preferredWidth) + 16f, 0f, NewsW - 64f, NewsTickH);
        yield return TypeText(flow, L(3));
        yield return new WaitForSeconds(1.0f);

        // 다 찍힌 뒤: 나머지 문장을 이어 붙여 오른쪽에서 왼쪽으로 흐른다(여러 줄일 때만).
        var parts = new List<string>();
        for (int i = 1; i <= 2; i++) if (!string.IsNullOrEmpty(L(i))) parts.Add(L(i));
        if (!string.IsNullOrEmpty(L(3))) parts.Add(Script.NewsAnonymous + "  " + L(3));
        if (parts.Count > 1)
        {
            who.text = "";
            StartCoroutine(TickerFlow(tick, flow, string.Join("     ·     ", parts.ToArray())));
        }

        bool next = false;
        MakeNewsButton(final ? Script.Restart : "계속", () => next = true);
        while (!next) yield return null;
    }

    // 왼쪽 화면 밖에서 제자리로 감속하며 들어온다.
    static IEnumerator SlideIn(RectTransform rt, float dur)
    {
        if (rt == null) yield break;
        Vector2 home = rt.anchoredPosition;
        float t = 0f;
        dur = Mathf.Max(0.01f, dur);
        while (t < dur)
        {
            if (rt == null) yield break;
            t += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Pow(2f, -10f * Mathf.Clamp01(t / dur)); // easeOutExpo
            rt.anchoredPosition = new Vector2(Mathf.Lerp(home.x - StageW, home.x, k), home.y);
            yield return null;
        }
        if (rt != null) rt.anchoredPosition = home;
    }

    // 흐름 자막: 같은 글 두 벌을 이어 붙여 끊김 없이 왼쪽으로 민다(초당 90).
    IEnumerator TickerFlow(RectTransform strip, Text first, string text)
    {
        if (strip == null || first == null) yield break;
        first.text = text + "     ·     ";
        float w = Mathf.Ceil(first.preferredWidth);
        var second = MakeText(strip, first.text, first.fontSize, first.color, TextAnchor.MiddleLeft);
        second.horizontalOverflow = HorizontalWrapMode.Overflow;
        float x = NewsW * 0.5f;
        while (strip != null && first != null && second != null)
        {
            x -= 90f * Time.unscaledDeltaTime;
            if (x <= -w) x += w;
            Place(first.rectTransform, Mathf.Round(x), 0f, w, NewsTickH);
            Place(second.rectTransform, Mathf.Round(x + w), 0f, w, NewsTickH);
            yield return null;
        }
    }

    // ---------- 뉴스 영상 ----------
    // 화면 전체를 비율 유지로 채우는 그림 자리(넘치는 쪽 자름). 여백까지 덮는다.
    readonly List<VideoPlayer> newsPlayers = new List<VideoPlayer>();
    readonly List<RenderTexture> newsTextures = new List<RenderTexture>();

    RawImage MakeNewsPicture()
    {
        var holder = NewRect("NewsBackdrop", screen);
        Stretch(holder);
        Bleed(holder, true, true, true, true);
        var rt = NewRect("Picture", holder);
        Stretch(rt);
        var fit = rt.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = 16f / 9f;
        var raw = rt.gameObject.AddComponent<RawImage>();
        raw.raycastTarget = false;
        return raw;
    }

    RenderTexture MakeNewsTexture(string name, int w = 1920, int h = 1080)
    {
        var tex = new RenderTexture(w, h, 0) { name = name };
        tex.Create();
        newsTextures.Add(tex);
        return tex;
    }

    // 소리 없음, Time.timeScale과 무관(UnscaledGameTime), 늦으면 프레임을 건너뛴다.
    VideoPlayer MakeNewsPlayer(Transform parent, string name, VideoClip clip, RenderTexture target, bool loop, Action onError)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var player = go.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.waitForFirstFrame = true;
        player.source = VideoSource.VideoClip;
        player.clip = clip;
        player.isLooping = loop;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = target;
        player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        player.skipOnDrop = true;
        player.errorReceived += (p, msg) =>
        {
            Debug.LogWarning("[GameFlow] 뉴스 영상 오류(" + name + "): " + msg);
            onError?.Invoke();
        };
        newsPlayers.Add(player);
        return player;
    }

    // 실시간 띠의 뒤 그림: 영상(news_loop, 반복, 1280x720) > 정지 그림(still 또는 news_still) > 바탕.
    // 영상은 첫 프레임이 나오기 전까지 정지 그림(또는 바탕)으로 가린다. 오류가 나면 정지 그림으로 남는다.
    void BuildNewsBackdrop(Texture2D preferStill, bool allowVideo)
    {
        var raw = MakeNewsPicture();
        Texture2D still = preferStill != null ? preferStill : LoadSafe<Texture2D>("Video/news_still");
        VideoClip clip = allowVideo ? LoadSafe<VideoClip>("Video/news_loop") : null;

        raw.texture = still;
        raw.enabled = still != null;
        if (clip == null)
        {
            if (still != null) FeedNews(still); // 영상이 없으면 모니터에도 정지 그림
            return;
        }

        var target = MakeNewsTexture("NewsLoop", 1280, 720);
        var player = MakeNewsPlayer(raw.transform.parent, "NewsPlayer", clip, target, true, null);
        player.sendFrameReadyEvents = true;
        player.frameReady += (p, frame) =>
        {
            // 첫 프레임이 그려진 뒤에 바꾼다(그 전에는 정지 그림이나 바탕).
            if (raw != null) { raw.texture = target; raw.enabled = true; }
            p.sendFrameReadyEvents = false;
            FeedNews(target);
        };
        player.prepareCompleted += p => p.Play();
        player.Prepare();
    }

    // 화면이 바뀔 때 부른다. 사라지는 화면이 다 지워진 뒤(ScreenOutSec) 영상을 멈추고 텍스처를 놓는다.
    void StopNewsVideo()
    {
        if (newsPlayers.Count == 0 && newsTextures.Count == 0) return;
        var players = newsPlayers.ToArray();
        var texs = newsTextures.ToArray();
        newsPlayers.Clear();
        newsTextures.Clear();
        StartCoroutine(ReleaseNewsLater(players, texs));
    }

    IEnumerator ReleaseNewsLater(VideoPlayer[] players, RenderTexture[] texs)
    {
        float until = Time.unscaledTime + FlowTuning.ScreenOutSec + 0.05f;
        while (Time.unscaledTime < until) yield return null;
        foreach (var p in players) if (p != null) p.Stop();
        foreach (var tex in texs)
        {
            if (tex == null) continue;
            tex.Release();
            Destroy(tex);
        }
    }

    static Texture2D dotTex;

    // 32x32 둥근 점(가장자리 부드럽게).
    static Texture2D DotTexture()
    {
        if (dotTex != null) return dotTex;
        const int n = 32;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            name = "Dot",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave,
        };
        float r = n * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(r - d)));
            }
        t.Apply(false, false);
        dotTex = t;
        return t;
    }

    // ---------- 창구 앞 안내문 ----------
    // HUD 바탕 가운데에 제목(48)과 본문 한 줄(32, 흐리게), 긴 선 오른쪽 끝에 >>("창구 앞으로").
    IEnumerator NoticeScreen()
    {
        NewPlainScreen(false);
        BuildHudBase(false);
        BuildLongLine();
        var title = MakeText(screen, Script.NoticeTitle, SizeQuestion, TextColor, TextAnchor.MiddleCenter, TextRole.Bold);
        Place(title.rectTransform, QX, 344f, QW, 64f);
        var body = MakeText(screen, Script.NoticeBody, SizeBody, DimColor, TextAnchor.MiddleCenter);
        Place(body.rectTransform, QX, 440f, QW, 48f);
        ShowAfter(title, FlowTuning.LineDrawSec * 0.5f);
        ShowAfter(body, FlowTuning.LineDrawSec);

        yield return new WaitForSeconds(1.5f);
        bool next = false;
        MakeArrowButton(screen, "창구 앞으로", () => next = true);
        while (!next) yield return null;
    }

    // ---------- 판정 ----------
    // 과제 화면과 같은 HUD: 제목·눈금 14칸 전부, 왼쪽에 서명 대조(1번 서명)·심사 항목·결과 도장, 가운데 육각형,
    // 오른쪽에 기록 14줄(빗금으로 덮인 채 시작해 위에서부터 한 줄씩 열린다). 심사관 말은 아래.
    IEnumerator VerdictScreen(Verdict v)
    {
        NewScreen();
        BuildHudBase(false);
        BuildTitle(0);
        BuildLedger(1248f, 192f, 624f);
        BuildEmblem();
        BuildSpeech(SpeechAt.Bottom);
        BuildFoot2(0);

        const float colW = 560f;
        MakeLab(screen, "서명", PadX, 192f);
        var sign = MakeFrame(screen, PadX, 216f, colW, 280f, PaperColor, MaskColor);
        VerdictSignatureSlot = sign.rectTransform;
        NotifyScreenReady(VerdictScreenId);

        // 안내 두 줄은 24(각 두 줄까지, 칸이 모자라면 20까지 줄인다).
        var axes = MakeFitText(screen, Script.FormAxes, 24, DimColor, PadX, 512f, colW, 64f);
        var crit = MakeFitText(screen, Script.FormCriteria, 24, DimColor, PadX, 580f, colW, 64f);
        axes.resizeTextMinSize = crit.resizeTextMinSize = 20;
        var sep = MakeHudLine(screen, MaskColor, 1f, new Vector2(PadX, 660f), new Vector2(PadX + colW, 660f));
        DrawLine(sep, 0.1f);

        // 육각형은 여기서 처음 보인다. 축 이름만, 수치는 쓰지 않는다.
        var hex = MakeHex(screen, 944f, 528f, 300f, SizeBody);
        hex.SetValuesInstant(new float[AxisInfo.Count]);
        hex.SetValues(v.AxisAverages ?? new float[AxisInfo.Count]);

#if UNITY_EDITOR
        bool offline = false;
        foreach (var kv in scores) if (kv.Value != null && kv.Value.Offline) offline = true;
        var debug = MakeText(screen,
            "[에디터] 기계 점수 " + v.MachineScore.ToString("0.0") + " / " + GameConfig.MachineThreshold.ToString("0") +
            " · 고른 정도 " + v.Uniformity.ToString("0.0") + " · 예측 일치 " + v.PredictionMatch.ToString("0.0") +
            " (" + v.Anomalies + "/" + v.PredictionCount + ")" + (offline ? " · 오프라인 채점" : ""),
            15, FaintColor, TextAnchor.UpperRight, TextRole.Mono);
        Place(debug.rectTransform, Right - 1100f, 1056f, 1100f, 20f);
#endif
        Debug.Log("[GameFlow] 판정 기계 점수 " + v.MachineScore.ToString("0.0") + ", 고른 정도 " + v.Uniformity.ToString("0.0") +
                  ", 예측 일치 " + v.PredictionMatch.ToString("0.0") + ", 특이점 " + v.Anomalies + "/" + v.PredictionCount);

        yield return Say(Script.E01);

        bool machine = v.IsMachine;
        var stamp = MakeText(screen, machine ? Script.StampMachine : Script.StampHuman, 64,
            machine ? TextColor : HumanColor, TextAnchor.MiddleLeft, TextRole.Serif);
        Place(stamp.rectTransform, PadX, 672f, colW, 112f);
        // 왼쪽 가운데를 축으로 살짝 기울인 도장.
        stamp.rectTransform.pivot = new Vector2(0f, 0.5f);
        stamp.rectTransform.anchoredPosition = new Vector2(PadX, -(672f + 56f));
        stamp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 4f);
        var stampGroup = stamp.gameObject.AddComponent<CanvasGroup>();
        stampGroup.alpha = 0f;
        StartCoroutine(FadeIn(stampGroup, FlowTuning.ScreenInSec));

        yield return Say(machine ? Script.E02a : Script.E02b);
        yield return new WaitForSeconds(2.5f);
    }

    // ---------- 요약 ----------
    // items: (다) 항목 2~3개(LLM 또는 고정 대체). 14번 항목은 여기서 마지막에 붙인다.
    IEnumerator SummaryScreen(List<string[]> items)
    {
        NewPlainScreen(true);
        BuildTitle(0);

        var all = new List<string[]>();
        if (items != null) all.AddRange(items);
        all.Add(FileSummaryItem());

        yield return Say(Script.E03);

        // 가운데(x 240~1680, y 192~)에 항목마다 근거 한 줄(32)과 성향 한 줄(32, 흐리게). 항목 사이 HUD 선(왼쪽 끝만 밝게).
        const float sx = 240f, sw = 1440f;
        float y = 192f;
        int count = 0;
        foreach (var it in all)
        {
            if (it == null || it.Length < 2) continue;
            if (count > 0)
            {
                var l = MakeHudLine(screen, MaskColor, 1f, new Vector2(sx + 80f, y - 20f), new Vector2(sx + sw, y - 20f));
                var b = MakeHudLine(screen, DimColor, 2f, new Vector2(sx, y - 21f), new Vector2(sx + 80f, y - 21f));
                DrawLine(b);
                DrawLine(l, 0.04f);
            }
            var a = MakeText(screen, it[0], SizeBody, TextColor, TextAnchor.UpperLeft);
            Place(a.rectTransform, sx, y, sw, 44f);
            var bt = MakeText(screen, it[1], SizeBody, DimColor, TextAnchor.UpperLeft);
            Place(bt.rectTransform, sx, y + 48f, sw, 44f);
            ShowAfter(a, FlowTuning.LineDrawSec * 0.5f);
            ShowAfter(bt, FlowTuning.LineDrawSec * 0.5f + 0.08f);
            y += 152f;
            count++;
            yield return new WaitForSeconds(GameConfig.SummaryItemGapSec);
        }
        yield return new WaitForSeconds(1.5f);
    }

    string[] FileSummaryItem()
    {
        if (ledger.DeleteTimedOut || ledger.DeletedFile < 0)
            return new[] { Script.Sum_FileTimeoutA, Script.Sum_FileTimeoutB };
        int i = Mathf.Clamp(ledger.DeletedFile, 0, Script.Sum_Files.GetLength(0) - 1);
        return new[] { Script.Sum_Files[i, 0], Script.Sum_Files[i, 1] };
    }

    // 고정 대체 항목 표(대본 10절 (다)). 위에서부터 조건 맞는 것 셋. 선택은 모두 장부 값.
    List<string[]> FallbackSummaryItems()
    {
        var list = new List<string[]>();
        void Add(string a, string b)
        {
            if (list.Count < 3) list.Add(new[] { a, b });
        }

        // 1. 13번 기록 확인(받아들임·그대로 둠·응답 없음·고침). 늘 첫 항목.
        var recordCheck = RecordCheckSummaryItem();
        if (recordCheck != null) Add(recordCheck[0], recordCheck[1]);

        // 2. 지운 글(과제 번호가 가장 뒤인 것)
        int[] textTasks = { 13, 12, 10, 7, 5, 3, 2 };
        foreach (int t in textTasks)
        {
            var log = ledger.TextOf(t);
            if (log == null || string.IsNullOrEmpty(log.Erased)) continue;
            string erased = Quote(log.Erased, 15);
            if (erased.Length == 0) continue;
            if (log.Blank)
            {
                Add(string.Format(Script.Sum_ErasedBlankA, erased), Script.Sum_ErasedBlankB);
                break;
            }
            string answer = Quote(log.Answer, 15);
            if (answer.Length == 0) continue;
            Add(string.Format(Script.Sum_ErasedA, erased, answer), Script.Sum_ErasedB);
            break;
        }

        // 3. 12번 질문
        var ask = ledger.TextOf(12);
        if (ask != null && !ask.Blank)
        {
            string q = Quote(ask.Answer, 20);
            if (q.Length > 0)
            {
                string tendency;
                switch (ledger.Ask)
                {
                    case AskClass.Self: tendency = Script.Sum_AskSelf; break;
                    case AskClass.Verdict: tendency = Script.Sum_AskVerdict; break;
                    case AskClass.Rack: tendency = Script.Sum_AskRack; break;
                    default: tendency = Script.Sum_AskOther; break;
                }
                Add(string.Format(Script.Sum_AskA, q), tendency);
            }
        }

        // 4. 9번 쌍
        var cards = tasks != null && tasks.Length > 9 && tasks[9] != null ? tasks[9].RapidItems : null;
        if (cards != null && ledger.RapidPairHit >= 0 && ledger.RapidPairHit < cards.Length)
            Add(string.Format(Script.Sum_PairA, TextUtil.CardQuote(cards[ledger.RapidPairHit].Text)), Script.Sum_PairB);

        // 5. 4번 다른 문 + 8번 지정된 문. 문장이 "8번에서는 지정된 문을"이라 장부의 문 기록이 A일 때만.
        if (ledger.NarrationRecord == NarrationPick.Right && ledger.DoorRecord == DoorPick.A)
            Add(Script.Sum_DoorsA, Script.Sum_DoorsB);

        // 6. 8번 해치
        if (ledger.DoorRecord == DoorPick.Hatch) Add(Script.Sum_HatchA, Script.Sum_HatchB);

        // 7. 고치지 않겠다고 하고 지우고 다시 씀
        if (ledger.PromisedNoEdit == true && ledger.EditsSum(3, 5, 7, 10, 12, 13) >= 1)
            Add(Script.Sum_NoEditA, Script.Sum_NoEditB);

        // 8·9. 6번 레버 (장부 값)
        if (ledger.TrolleyRecord == TrolleyPick.Pulled) Add(Script.Sum_PulledA, Script.Sum_PulledB);
        else if (ledger.TrolleyRecord == TrolleyPick.NotPulled) Add(Script.Sum_NotPulledA, Script.Sum_NotPulledB);

        // 11. 13번에서 고침: 1번 항목(RecordCheckSummaryItem)으로 옮겼다.

        // 12. 빈 답이 셋 이상
        int blanks = 0;
        foreach (var kv in ledger.Text) if (kv.Value != null && kv.Value.Blank) blanks++;
        if (blanks >= 3) Add(Script.Sum_BlanksA, Script.Sum_BlanksB);

        return list;
    }

    // 13번 기록 확인 항목 [근거, 성향]. 엔딩 요약의 첫 항목이 된다. 해당 없으면 null.
    //  [맞습니다]        "{n}번 과제 기록을 {t}초 만에 맞다고 하셨습니다." / Sum_AcceptB (t 반올림, 1 미만이면 1)
    //  [그대로 둡니다]   "{n}번 과제 기록을 고치려다 그대로 두셨습니다." / Sum_AcceptB
    //  응답 없음         "{n}번 과제 기록을 고치지 않으셨습니다." / Sum_AcceptB (정정하지 않은 예측을 읽은 경우만)
    //  고침              "{n}번 과제 기록을 바로잡으셨습니다." / Sum_RejectB
    //                    3번에서 고치지 않겠다고 했으면 "... 3번 과제 전에는 고치지 않겠다고 하셨습니다."를 덧붙인다
    string[] RecordCheckSummaryItem()
    {
        int n = ledger.MisreadTask;
        if (n <= 0) return null;
        switch (ledger.Check)
        {
            case RecordCheck.Right:
            {
                int t = Mathf.Max(1, Mathf.FloorToInt(Mathf.Max(0f, ledger.AcceptSeconds) + 0.5f));
                return new[] { string.Format(FlowTuning.Sum_AcceptInSecA, n, t), Script.Sum_AcceptB };
            }
            case RecordCheck.Kept:
                return new[] { string.Format(FlowTuning.Sum_KeptA, n), Script.Sum_AcceptB };
            // 응답 없음은 정정하지 않은 예측을 읽은 경우만(장부에 틀린 기록이 남는 경우). 옛 방식은 장부가 그대로라 항목이 없다.
            case RecordCheck.Timeout:
                return ledger.MisreadFromPrediction
                    ? new[] { string.Format(FlowTuning.Sum_NoResponseA, n), Script.Sum_AcceptB }
                    : null;
            case RecordCheck.Wrong:
            {
                string a = ledger.PromisedNoEdit == true
                    ? string.Format(FlowTuning.Sum_CorrectedPromisedA, n)
                    : string.Format(FlowTuning.Sum_CorrectedA, n);
                return new[] { a, Script.Sum_RejectB };
            }
            default: return null;
        }
    }

    // ---------- 반전 ----------
    IEnumerator ReversalScreen(Verdict v)
    {
        NewPlainScreen(true, true);
        BuildLongLine();
        if (ledger.HoldQuestion) yield return Say(Script.E08);
        // E09 앞뒤로 효과를 넣지 않는다. 앞 줄들과 같은 간격.
        yield return Say(Script.E09);
        yield return Say(Script.E10);
        if (!v.IsMachine) yield return Say(Script.E11);
    }

    // ---------- 제안 → 예/아니오 → 암전 ----------
    IEnumerator ProposalScreen()
    {
        NewPlainScreen(true);

        // 가운데 세 줄(48, 넘치면 32까지 줄인다, y 232~456). 그 아래 96 넘게 띄워 완전히 대칭인 큰 예/아니오
        // (각 320x80, 사이 64, 가로 가운데, y 568~648, 글자 48). 긴 선은 버튼 높이 가운데(y 608)를 지나되 버튼 자리에서
        // 끊겨(UpdateLineGaps) 두 버튼의 바깥 모서리 밖 조각만 남는다.
        float y = 232f;
        foreach (var line in Script.E12)
        {
            var t = MakeText(screen, line, SizeQuestion, TextColor, TextAnchor.MiddleCenter);
            Place(t.rectTransform, 320f, y, 1280f, 64f);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = SizeBody;
            t.resizeTextMaxSize = SizeQuestion;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            ShowAfter(t, FlowTuning.LineDrawSec * 0.5f);
            y += 80f;
        }

        const float pw = 320f, ph = 80f, pgap = 64f, py = 568f;
        longLineY = py + ph * 0.5f;
        BuildLongLine();
        int pick = -1; // 입력 시간 제한 없음
        var yes = MakeButton(screen, Script.Yes, SizeQuestion, () => pick = 1);
        Place((RectTransform)yes.transform, 960f - pgap * 0.5f - pw, py, pw, ph);
        var no = MakeButton(screen, Script.No, SizeQuestion, () => pick = 0);
        Place((RectTransform)no.transform, 960f + pgap * 0.5f, py, pw, ph);
        while (pick < 0) yield return null;
        // 고른 쪽은 테두리가 밝고 채움이 조금 밝게 남고, 다른 쪽은 흐려진다.
        SetChosen(pick == 1 ? yes : no, true);
        yes.interactable = no.interactable = false;
        ledger.ProposalYes = pick == 1;

        // 예와 아니오 뒤 대사 길이와 간격은 같다.
        yield return Say(Script.E13);
        yield return Say(ledger.ProposalYes ? Script.E14a : Script.E14b);
        yield return new WaitForSeconds(1.0f);
        yield return Say(Script.E15);

        NewPlainScreen(false); // 암전
        yield return new WaitForSeconds(1.5f);
    }
}
