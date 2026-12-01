using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using NewLife.AI.Embedding;
using NewLife.AI.Models;
using NewLife.Remoting;
using NewLife.Serialization;

namespace NewLife.AI.Clients.OpenAI;

/// <summary>OpenAIChatClient 多模态能力扩展（partial）。
/// 提供图像编辑、语音识别（Whisper STT）、嵌入向量等 OpenAI 协议的多模态能力实现。</summary>
public partial class OpenAIChatClient
{
    #region 图像编辑（/v1/images/edits）
    /// <summary>图像编辑（含 Inpainting）。POST /v1/images/edits，multipart/form-data 格式</summary>
    /// <param name="request">图像编辑请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图像生成响应</returns>
    public virtual async Task<ImageGenerationResponse?> EditImageAsync(ImageEditsRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.ImageStream == null) throw new ArgumentException(L.T("ImageStream cannot be empty"), nameof(request));
        if (String.IsNullOrWhiteSpace(request.Prompt)) throw new ArgumentException(L.T("Prompt cannot be empty"), nameof(request));

        var url = BuildApiUrl("/v1/images/edits");

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(request.Prompt), "prompt");
        if (!String.IsNullOrEmpty(request.Model)) form.Add(new StringContent(request.Model!), "model");
        if (!String.IsNullOrEmpty(request.Size)) form.Add(new StringContent(request.Size!), "size");

        var imageContent = new StreamContent(request.ImageStream);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(imageContent, "image", request.ImageFileName ?? "image.png");

        if (request.MaskStream != null)
        {
            var maskContent = new StreamContent(request.MaskStream);
            maskContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(maskContent, "mask", request.MaskFileName ?? "mask.png");
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        SetHeaders(req, null, _options);

        using var resp = await HttpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (!resp.IsSuccessStatusCode)
            throw new ApiException((Int32)resp.StatusCode, json);

        return ParseImageGenerationResponse(json);
    }
    #endregion

    #region 语音识别（STT，/v1/audio/transcriptions）
    /// <summary>默认语音识别模型。OpenAI 已公告 whisper-1 与 gpt-4o-transcribe 系列于 2027-02-26 停用，替代为 gpt-transcribe</summary>
    /// <remarks>兼容服务商如需沿用 whisper-1，请在 TranscriptionRequest.Model 或 AiClientOptions.Model 中显式指定</remarks>
    public virtual String DefaultTranscriptionModel => "gpt-transcribe";

    /// <summary>语音识别（STT）。POST /v1/audio/transcriptions，multipart/form-data 格式</summary>
    /// <param name="request">语音识别请求。File + FileName 必填（OpenAI 不支持远程 URL）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>识别响应</returns>
    public virtual async Task<TranscriptionResponse> TranscribeAsync(TranscriptionRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.File == null)
            throw new ArgumentException(L.T("OpenAI Whisper only supports file stream uploads; provide audio through the File field"), nameof(request));

        var url = BuildApiUrl("/v1/audio/transcriptions");

        using var form = new MultipartFormDataContent();
        var fileContent = new StreamContent(request.File);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(fileContent, "file", request.FileName ?? "audio.mp3");

        var model = ResolveTranscriptionModel(request.Model);
        form.Add(new StringContent(model), "model");
        if (!String.IsNullOrEmpty(request.Language)) form.Add(new StringContent(request.Language!), "language");
        if (!String.IsNullOrEmpty(request.Prompt)) form.Add(new StringContent(request.Prompt!), "prompt");
        if (!String.IsNullOrEmpty(request.ResponseFormat)) form.Add(new StringContent(request.ResponseFormat!), "response_format");
        if (request.Temperature.HasValue) form.Add(new StringContent(request.Temperature.Value.ToString("0.##")), "temperature");
        if (request.TimestampGranularities != null)
        {
            foreach (var g in request.TimestampGranularities)
                form.Add(new StringContent(g), "timestamp_granularities[]");
        }
        if (request.ChunkingStrategy != null)
            form.Add(new StringContent(JsonHost.Write(request.ChunkingStrategy) ?? "{}"), "chunking_strategy");
        if (request.Include != null)
        {
            foreach (var item in request.Include)
                form.Add(new StringContent(item), "include[]");
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        SetHeaders(req, null, _options);

        using var resp = await HttpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new ApiException((Int32)resp.StatusCode, body);

        return ParseTranscriptionResponse(body, request.ResponseFormat);
    }

    /// <summary>解析语音识别模型：请求指定 → 客户端默认模型 → <see cref="DefaultTranscriptionModel"/></summary>
    /// <param name="modelId">请求中的模型编码，可为空</param>
    /// <returns>最终使用的模型编码</returns>
    protected virtual String ResolveTranscriptionModel(String? modelId)
    {
        if (!modelId.IsNullOrEmpty()) return modelId!;
        if (!_options.Model.IsNullOrEmpty()) return _options.Model!;
        return DefaultTranscriptionModel;
    }

    /// <summary>解析语音识别响应。json/verbose_json 走 JSON 解析；text/srt/vtt 直接放入 Text</summary>
    /// <param name="body">响应体</param>
    /// <param name="responseFormat">请求中指定的响应格式</param>
    /// <returns>识别响应</returns>
    protected virtual TranscriptionResponse ParseTranscriptionResponse(String body, String? responseFormat)
    {
        // 文本格式：直接当作 Text 返回
        if (responseFormat is "text" or "srt" or "vtt")
            return new TranscriptionResponse { Text = body };

        var dic = JsonParser.Decode(body);
        if (dic == null) return new TranscriptionResponse { Text = body };

        var resp = new TranscriptionResponse
        {
            Task = dic["task"] as String,
            Text = dic["text"] as String,
            Language = dic["language"] as String,
            Duration = dic.TryGetValue("duration", out var d) ? d.ToDouble() : null,
        };

        if (dic.TryGetValue("usage", out var usageObj) && usageObj is IDictionary<String, Object> usageDic)
        {
            resp.Usage = new TranscriptionUsage
            {
                Type = usageDic.TryGetValue("type", out var type) ? type as String : null,
                Seconds = usageDic.TryGetValue("seconds", out var sec) ? sec.ToDouble() : null,
                InputTokens = usageDic.TryGetValue("input_tokens", out var it) ? it.ToInt() : 0,
                OutputTokens = usageDic.TryGetValue("output_tokens", out var ot) ? ot.ToInt() : 0,
                TotalTokens = usageDic.TryGetValue("total_tokens", out var tt) ? tt.ToInt() : 0,
            };
        }

        if (dic.TryGetValue("segments", out var segs) && segs is IList<Object> segList)
        {
            var items = new List<TranscriptionSegment>(segList.Count);
            foreach (var s in segList)
            {
                if (s is not IDictionary<String, Object> sd) continue;
                items.Add(new TranscriptionSegment
                {
                    Id = sd.TryGetValue("id", out var id) ? id.ToInt() : 0,
                    Start = sd.TryGetValue("start", out var st) ? st.ToDouble() : 0,
                    End = sd.TryGetValue("end", out var en) ? en.ToDouble() : 0,
                    Text = sd.TryGetValue("text", out var tx) ? tx as String : null,
                });
            }
            resp.Segments = items;
        }

        if (dic.TryGetValue("words", out var wds) && wds is IList<Object> wdList)
        {
            var items = new List<TranscriptionWord>(wdList.Count);
            foreach (var w in wdList)
            {
                if (w is not IDictionary<String, Object> wd) continue;
                items.Add(new TranscriptionWord
                {
                    Start = wd.TryGetValue("start", out var st) ? st.ToDouble() : 0,
                    End = wd.TryGetValue("end", out var en) ? en.ToDouble() : 0,
                    Word = wd.TryGetValue("word", out var w2) ? w2 as String : null,
                });
            }
            resp.Words = items;
        }

        return resp;
    }
    #endregion

    #region 嵌入向量（IEmbeddingClient 实现）
    private EmbeddingClientMetadata? _embeddingMetadata;

    /// <summary>嵌入客户端元数据。实现 <see cref="IEmbeddingClient"/></summary>
    public EmbeddingClientMetadata Metadata => _embeddingMetadata ??=
        new EmbeddingClientMetadata(Name, _options.GetEndpoint(DefaultEndpoint), _options.Model);

    /// <summary>嵌入路径。默认 /v1/embeddings，子类可重写以适配服务商差异</summary>
    protected virtual String EmbeddingPath => "/v1/embeddings";

    /// <summary>生成嵌入向量。POST <see cref="EmbeddingPath"/>，使用当前客户端的 HttpClient 与认证头</summary>
    /// <param name="request">嵌入请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>嵌入响应</returns>
    public virtual async Task<EmbeddingResponse> GenerateAsync(EmbeddingRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        var dic = new Dictionary<String, Object>();

        // 单条输入直接传字符串，多条传数组（节省序列化开销）
        if (request.Input.Count == 1)
            dic["input"] = request.Input[0];
        else
            dic["input"] = request.Input;

        if (request.Model != null) dic["model"] = request.Model;
        else if (_options.Model != null) dic["model"] = _options.Model;
        if (request.Dimensions != null) dic["dimensions"] = request.Dimensions.Value;
        if (request.EncodingFormat != null) dic["encoding_format"] = request.EncodingFormat;
        if (request.User != null) dic["user"] = request.User;

        // IExtend 扩展参数，由模型定制化设置（如 EmbeddingModelSetting）传入
        if (request.Items is { Count: > 0 })
        {
            foreach (var kv in request.Items)
            {
                if (kv.Value != null)
                    dic[kv.Key] = kv.Value;
            }
        }

        var body = JsonHost.Write(dic);
        var url = BuildApiUrl(EmbeddingPath);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url);
        SetHeaders(httpRequest, null, _options);
        httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var httpResponse = await HttpClient.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        var responseText = await httpResponse.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (!httpResponse.IsSuccessStatusCode)
            throw new ApiException((Int32)httpResponse.StatusCode, responseText);

        return ParseEmbeddingResponse(responseText);
    }

    /// <summary>解析嵌入响应 JSON</summary>
    /// <param name="json">JSON 字符串</param>
    /// <returns>嵌入响应</returns>
    protected virtual EmbeddingResponse ParseEmbeddingResponse(String json)
    {
        var dic = JsonParser.Decode(json);
        if (dic == null) throw new InvalidOperationException(L.T("Unable to parse embedding API response"));

        var response = new EmbeddingResponse { Model = dic["model"] as String };

        // 解析 data 数组
        if (dic["data"] is IList<Object> dataList)
        {
            var items = new List<EmbeddingItem>(dataList.Count);
            foreach (var item in dataList)
            {
                if (item is not IDictionary<String, Object> itemDic) continue;

                var ei = new EmbeddingItem { Index = itemDic["index"].ToInt() };

                if (itemDic["embedding"] is IList<Object> embList)
                {
                    var arr = new Single[embList.Count];
                    for (var i = 0; i < embList.Count; i++)
                        arr[i] = (Single)embList[i].ToDouble();
                    ei.Embedding = arr;
                }

                items.Add(ei);
            }
            response.Data = items;
        }

        // 解析 usage
        if (dic["usage"] is IDictionary<String, Object> usageDic)
        {
            response.Usage = new EmbeddingUsage
            {
                PromptTokens = usageDic["prompt_tokens"].ToInt(),
                TotalTokens = usageDic["total_tokens"].ToInt(),
            };
        }

        return response;
    }
    #endregion
}
