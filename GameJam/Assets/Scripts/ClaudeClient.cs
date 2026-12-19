using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// Claude Messages API 호출. 성공하면 text 블록을 이어 붙인 글을, 실패하면 null을 넘긴다.
// 중계 서버(GameConfig.ProxyUrl)가 먼저다. 개발용 키는 환경 변수 → 프로젝트 폴더의 키 파일 순으로 찾는다. 키는 로그에 찍지 않는다.
public static class ClaudeClient
{
#pragma warning disable 0649 // JsonUtility가 채우는 필드
    [Serializable]
    private class Message
    {
        public string role;
        public string content;
    }

    [Serializable]
    private class ThinkingConfig
    {
        public string type;
    }

    [Serializable]
    private class MessagesRequest
    {
        public string model;
        public int max_tokens;
        public string system;
        public Message[] messages;
        public ThinkingConfig thinking;
    }

    [Serializable]
    private class ContentBlock
    {
        public string type;
        public string text;
    }

    [Serializable]
    private class ApiError
    {
        public string type;
        public string message;
    }

    [Serializable]
    private class MessagesResponse
    {
        public ContentBlock[] content;
        public string stop_reason;
        public ApiError error;
    }

    private static string cachedKey;
    private static bool keyLoaded;

    [Serializable]
    private class ProxyRequest
    {
        public string system;
        public string user;
    }

    // 중계 서버 주소가 있으면 그쪽으로 먼저 보낸다.
    public static bool UseProxy => !string.IsNullOrEmpty(GameConfig.ProxyUrl);

    // 부를 길이 있으면 true(중계 서버 또는 개발용 키). 없으면 요청 없이 오프라인 채점으로 넘어가면 된다.
    public static bool HasApiKey => UseProxy || !string.IsNullOrEmpty(GetApiKey());

    private static string GetApiKey()
    {
        if (keyLoaded) return cachedKey;
        keyLoaded = true;

        try
        {
            string env = Environment.GetEnvironmentVariable(GameConfig.ApiKeyEnv);
            if (!string.IsNullOrWhiteSpace(env))
            {
                cachedKey = env.Trim();
                return cachedKey;
            }

            string path = Path.Combine(Application.dataPath, "..", GameConfig.ApiKeyFile);
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    // .env 형식: ANTHROPIC_API_KEY=값. 주석(#)과 다른 변수는 건너뛴다.
                    string k = line.Trim().Trim('\uFEFF');
                    if (k.Length == 0 || k.StartsWith("#")) continue;
                    string prefix = GameConfig.ApiKeyEnv + "=";
                    if (!k.StartsWith(prefix)) continue;
                    k = k.Substring(prefix.Length).Trim().Trim('"', '\'');
                    if (k.Length > 0)
                    {
                        cachedKey = k;
                        break;
                    }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Claude] 키 읽기 실패: " + e.GetType().Name);
            cachedKey = null;
        }

        if (string.IsNullOrEmpty(cachedKey) && !UseProxy)
            Debug.Log("[Claude] API 키 없음. 오프라인 채점으로 진행합니다.");
        return cachedKey;
    }

    // 실패해도 반드시 onDone을 한 번 부른다(null).
    // 순서: 중계 서버 → (안 되면) 개발용 키로 직접. 빌드에는 키 파일이 없으니 중계 서버만 쓴다.
    public static IEnumerator Send(string system, string user, Action<string> onDone)
    {
        string text = null;

        if (UseProxy)
        {
            byte[] proxyBody = null;
            try
            {
                proxyBody = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new ProxyRequest { system = system ?? "", user = user }));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Claude] 요청 생성 실패: " + e.Message);
            }

            if (proxyBody != null)
                yield return Post(GameConfig.ProxyUrl, proxyBody, "x-client", GameConfig.ProxyClientId, null, null, r => text = r);

            if (!string.IsNullOrEmpty(text))
            {
                onDone?.Invoke(text);
                yield break;
            }
        }

        string key = GetApiKey();
        if (string.IsNullOrEmpty(key))
        {
            onDone?.Invoke(null);
            yield break;
        }

        byte[] body;
        try
        {
            var req = new MessagesRequest
            {
                model = GameConfig.Model,
                max_tokens = GameConfig.MaxTokens,
                system = system,
                messages = new[] { new Message { role = "user", content = user } },
                // 짧은 JSON 채점이라 생각은 끈다. 켜 두면 생각이 MaxTokens를 먹어 답이 잘릴 수 있다.
                thinking = new ThinkingConfig { type = "disabled" },
            };
            body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(req));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Claude] 요청 생성 실패: " + e.Message);
            onDone?.Invoke(null);
            yield break;
        }

        yield return Post(GameConfig.ApiUrl, body, "x-api-key", key, "anthropic-version", GameConfig.ApiVersion, r => text = r);
        onDone?.Invoke(string.IsNullOrEmpty(text) ? null : text);
    }

    // 한 번 보내고 text 블록을 이어 붙여 넘긴다. 실패하면 null. 머리글 값은 로그에 찍지 않는다.
    private static IEnumerator Post(string url, byte[] body, string h1, string v1, string h2, string v2, Action<string> onText)
    {
        using (var www = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
        {
            www.uploadHandler = new UploadHandlerRaw(body);
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("content-type", "application/json");
            if (!string.IsNullOrEmpty(h1)) www.SetRequestHeader(h1, v1);
            if (!string.IsNullOrEmpty(h2)) www.SetRequestHeader(h2, v2);
            www.timeout = GameConfig.RequestTimeoutSec;

            yield return www.SendWebRequest();

            string raw = www.downloadHandler != null ? www.downloadHandler.text : null;

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("[Claude] 요청 실패: " + www.responseCode + " " + www.error + " " + ErrorText(raw));
                onText?.Invoke(null);
                yield break;
            }

            string text = null;
            try
            {
                var res = JsonUtility.FromJson<MessagesResponse>(raw);
                if (res == null)
                {
                    Debug.LogWarning("[Claude] 빈 응답");
                }
                else if (res.stop_reason == "refusal")
                {
                    Debug.LogWarning("[Claude] 모델이 응답을 거절했습니다(refusal).");
                }
                else if (res.content != null)
                {
                    // 블록은 위치가 아니라 type으로 고른다.
                    var sb = new StringBuilder();
                    foreach (var block in res.content)
                    {
                        if (block != null && block.type == "text" && !string.IsNullOrEmpty(block.text))
                            sb.Append(block.text);
                    }
                    text = sb.ToString();
                    if (res.stop_reason == "max_tokens")
                        Debug.LogWarning("[Claude] max_tokens에서 잘렸습니다. 파싱을 시도합니다.");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Claude] 응답 파싱 실패: " + e.Message);
            }

            onText?.Invoke(string.IsNullOrEmpty(text) ? null : text);
        }
    }

    private static string ErrorText(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        try
        {
            var res = JsonUtility.FromJson<MessagesResponse>(raw);
            if (res != null && res.error != null)
                return res.error.type + ": " + res.error.message;
        }
        catch (Exception) { }
        return raw.Length > 300 ? raw.Substring(0, 300) : raw;
    }
}
