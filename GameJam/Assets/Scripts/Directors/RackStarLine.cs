using UnityEngine;
using UnityEngine.UI;

// 12번 서버실: 들어서고 8~10초 뒤 ★ 줄(업무 도구 도입 제안 첫 문장)을 랙에 한 번 지나가게 한다(대본 12절).
// RackTicker를 고치지 않고, 지연이 지난 뒤 아래에서 막 들어온 줄(아직 보이지 않는 줄)의 글만 ★ 줄로 바꾼다.
// 그래서 다른 줄과 같은 속도, 같은 글자체로 흐른다. 티커 오브젝트에 붙어 티커와 함께 사라진다.
public class RackStarLine : MonoBehaviour
{
    RackTicker ticker;
    string line;
    float armAt;     // 이 시각부터 새 줄을 기다린다
    float giveUpAt;  // 이때까지 새 줄이 없으면 그만둔다
    Text lowest;
    bool done;

    // 티커에 붙인다. delaySec 뒤 처음 들어오는 줄을 바꾼다. waitSec 안에 새 줄이 없으면 띄우지 않는다.
    public static RackStarLine Attach(RackTicker ticker, string line, float delaySec, float waitSec)
    {
        if (ticker == null || string.IsNullOrEmpty(line)) return null;
        var s = ticker.gameObject.AddComponent<RackStarLine>();
        s.ticker = ticker;
        s.line = line;
        s.armAt = Time.unscaledTime + Mathf.Max(0f, delaySec);
        s.giveUpAt = s.armAt + Mathf.Max(0f, waitSec);
        return s;
    }

    // 지금 화면에 이미 나왔는가.
    public bool Done => done;

    // RackTicker.Update가 새 줄을 들인 뒤, 그려지기 전에 본다.
    void LateUpdate()
    {
        if (done || ticker == null) return;
        var now = Lowest();
        if (Time.unscaledTime < armAt)
        {
            lowest = now;
            return;
        }
        if (now != null && now != lowest)
        {
            now.text = line;
            done = true;
            enabled = false;
            return;
        }
        lowest = now;
        if (Time.unscaledTime > giveUpAt) enabled = false;
    }

    // 지금 흐르는 줄 중 가장 아래 줄(방금 들어온 줄).
    Text Lowest()
    {
        Text best = null;
        float y = float.MaxValue;
        var t = ticker.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            var c = t.GetChild(i);
            if (!c.gameObject.activeSelf) continue;
            var tx = c.GetComponent<Text>();
            if (tx == null) continue;
            float cy = tx.rectTransform.anchoredPosition.y;
            if (cy < y)
            {
                y = cy;
                best = tx;
            }
        }
        return best;
    }
}
