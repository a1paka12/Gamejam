using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 한글 입력칸. legacy InputField에서 Mac 한글 IME로 "임"을 치면 입력칸에 "ㅇ임"이 되는 것을 막는다.
//
// 원인(uGUI InputField.cs를 읽고 확인한 경로)
//  - 글자는 OnUpdateSelected → Event.PopEvent → KeyPressed(evt) → Append(evt.character)로 들어온다.
//  - 조합 중인 글자는 text에 넣지 않고 UpdateLabel이 화면에만 끼워 넣는다(compositionString은 BaseInput,
//    곧 UnityEngine.Input.compositionString. Input System의 BaseInputOverride는 어디에서도 쓰이지 않는다).
//  - OnUpdateSelected가 거르는 것은 "조합이 끝날 때" 오는 글자 없는 키 이벤트뿐이다(m_IsCompositionActive &&
//    compositionString 빈칸 && character == 0). 조합이 "시작될 때" 키 이벤트에 자모가 실려 오면
//    (조합이 아직 비어 있어 m_IsCompositionActive가 false) 그대로 Append되어 text에 "ㅇ"이 들어가고,
//    IME 조합 "ㅇ"→"이"→"임"이 그 뒤에 그려져 "ㅇ임"이 된다.
//
// 처리: Append(char)를 가로챈다. 직전 프레임까지 조합이 비어 있었는데 호환 자모 한 글자가 들어오면 바로 넣지 않고
// 잠깐(WindowSec) 들고 있는다. 그사이 조합이 시작되고 그 첫 글자의 초성(또는 자모)이 같으면 IME가 같은 글자를
// 조합하는 것이므로 들고 있던 자모를 버린다. 조합이 시작되지 않거나 다른 글자로 시작하면, 또는 다른 글자가
// 들어오거나 입력칸이 꺼지면 들고 있던 자모를 그 자리에 넣는다(잃지 않는다).
// 직전 프레임에 조합이 있었던 경우("ㅋㅋ"를 이어 칠 때 앞 글자가 확정되는 것)는 건드리지 않는다.
//
// Windows: 한글 IME는 조합이 끝날 때만 글자를 보낸다. 그때는 직전 프레임에 조합이 있었으므로 위 조건에 걸리지 않는다.
// (한 프레임 안에 조합 시작과 확정이 모두 일어나면 그 자모는 WindowSec만큼 늦게 들어간다.)
public class HangulInputGuard : InputField
{
    // 들고 있는 자모를 버릴지 기다리는 시간.
    public const float WindowSec = 0.2f;

    char pending;          // 들고 있는 자모. 없으면 '\0'
    float pendingAt;
    string lastFrameComposition = "";
    bool flushing;

    // 입력칸이 그리는 것과 같은 곳(입력 모듈의 BaseInput)에서 읽은 지금 조합 문자열. 없으면 "".
    public string Composition
    {
        get
        {
            var es = EventSystem.current;
            var module = es != null ? es.currentInputModule : null;
            var bi = module != null ? module.input : null;
            string s = bi != null ? bi.compositionString : null;
            return s ?? "";
        }
    }

    protected override void Append(char input)
    {
        if (flushing)
        {
            base.Append(input);
            return;
        }
        FlushPending();
        if (HangulText.IsCompatJamo(input) && string.IsNullOrEmpty(lastFrameComposition) && isFocused)
        {
            pending = input;
            pendingAt = Time.unscaledTime;
            CheckPending(); // 같은 프레임에 조합이 이미 시작됐을 수 있다
            return;
        }
        base.Append(input);
    }

    protected override void LateUpdate()
    {
        base.LateUpdate();
        CheckPending();
        lastFrameComposition = Composition;
    }

    public override void OnDeselect(BaseEventData eventData)
    {
        FlushPending();
        base.OnDeselect(eventData);
    }

    protected override void OnDisable()
    {
        FlushPending();
        base.OnDisable();
    }

    void CheckPending()
    {
        if (pending == '\0') return;
        string comp = Composition;
        if (comp.Length > 0)
        {
            if (HangulText.SameInitial(pending, comp[0])) pending = '\0'; // IME가 같은 글자를 조합 중: 겹친 자모를 버린다
            else FlushPending();
            return;
        }
        if (Time.unscaledTime - pendingAt >= WindowSec) FlushPending();
    }

    // 들고 있는 자모를 지금 커서 자리에 넣는다. 제출 직전에도 부른다.
    public void FlushPending()
    {
        if (pending == '\0') return;
        char c = pending;
        pending = '\0';
        flushing = true;
        try { base.Append(c); }
        finally { flushing = false; }
        UpdateLabel();
    }
}

// 한글 자모·완성형 계산. UnityEngine에 기대지 않는다.
public static class HangulText
{
    // 초성 19자에 대응하는 호환 자모(U+3131~).
    static readonly char[] ChoseongCompat =
    {
        'ㄱ', 'ㄲ', 'ㄴ', 'ㄷ', 'ㄸ', 'ㄹ', 'ㅁ', 'ㅂ', 'ㅃ', 'ㅅ', 'ㅆ', 'ㅇ', 'ㅈ', 'ㅉ', 'ㅊ', 'ㅋ', 'ㅌ', 'ㅍ', 'ㅎ',
    };

    public static bool IsCompatJamo(char c) => c >= '\u3131' && c <= '\u318E';
    public static bool IsSyllable(char c) => c >= '\uAC00' && c <= '\uD7A3';

    // 완성형 글자의 초성을 호환 자모로. 완성형이 아니면 '\0'.
    public static char InitialOf(char syllable)
    {
        if (!IsSyllable(syllable)) return '\0';
        int idx = (syllable - 0xAC00) / 588;
        return idx >= 0 && idx < ChoseongCompat.Length ? ChoseongCompat[idx] : '\0';
    }

    // jamo가 first(조합 문자열의 첫 글자)와 같은 자모이거나 first의 초성인가.
    public static bool SameInitial(char jamo, char first)
    {
        if (!IsCompatJamo(jamo)) return false;
        if (first == jamo) return true;
        return InitialOf(first) == jamo;
    }

    // 입력칸 글(text) 뒤에 조합 중인 글(comp)을 붙인다. 겹치는 부분은 한 번만 남긴다.
    //  - text가 comp 첫 글자의 초성 자모로 끝나면(예: "ㅇ" + "임") 그 자모를 빼고 붙인다(앞 글자가 자모면 "ㅋㅋ"로 보고 두지 않는다)
    //  - mayContainComp(입력칸이 조합을 확정해 넣었을 수 있음)일 때만: text가 이미 comp로 끝나면 그대로,
    //    comp의 앞부분으로 끝나면 나머지만 붙인다. 입력칸이 포커스를 가진 동안에는 조합이 text에 들어가지 않으므로
    //    이 검사를 하지 않는다("하하" + 조합 "하"는 "하하하"가 맞다).
    public static string MergeComposition(string text, string comp, bool mayContainComp = false)
    {
        text = text ?? "";
        if (string.IsNullOrEmpty(comp)) return text;
        if (mayContainComp)
        {
            if (text.EndsWith(comp, System.StringComparison.Ordinal)) return text;
            for (int k = comp.Length - 1; k >= 1; k--)
            {
                if (text.EndsWith(comp.Substring(0, k), System.StringComparison.Ordinal))
                    return text + comp.Substring(k);
            }
        }
        if (text.Length > 0 && SameInitial(text[text.Length - 1], comp[0]) &&
            (text.Length < 2 || !IsCompatJamo(text[text.Length - 2])))
            return text.Substring(0, text.Length - 1) + comp;
        return text + comp;
    }
}
