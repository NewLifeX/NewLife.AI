using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Web.Script.Serialization;
using System.Xml.Serialization;
using NewLife;
using NewLife.Data;
using XCode;
using XCode.Cache;
using XCode.Configuration;
using XCode.DataAccessLayer;

namespace NewLife.ChatAI.Entity;

/// <summary>对话消息。会话中的单条发言，包括用户消息和AI回复</summary>
[Serializable]
[DataObject]
[Description("对话消息。会话中的单条发言，包括用户消息和AI回复")]
[BindIndex("IX_ChatMessage_ConversationId_Id", false, "ConversationId,Id")]
[BindTable("ChatMessage", Description = "对话消息。会话中的单条发言，包括用户消息和AI回复", ConnName = "ChatAI", DbType = DatabaseType.None)]
public partial class ChatMessage
{
    #region 属性
    private Int64 _Id;
    /// <summary>编号</summary>
    [DisplayName("编号")]
    [Description("编号")]
    [DataObjectField(true, false, false, 0)]
    [BindColumn("Id", "编号", "", DataScale = "time")]
    public Int64 Id { get => _Id; set { if (OnPropertyChanging("Id", value)) { _Id = value; OnPropertyChanged("Id"); } } }

    private Int64 _ConversationId;
    /// <summary>会话。所属会话</summary>
    [DisplayName("会话")]
    [Description("会话。所属会话")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ConversationId", "会话。所属会话", "")]
    public Int64 ConversationId { get => _ConversationId; set { if (OnPropertyChanging("ConversationId", value)) { _ConversationId = value; OnPropertyChanged("ConversationId"); } } }

    private String? _Role;
    /// <summary>角色。User=用户, Assistant=AI助手</summary>
    [DisplayName("角色")]
    [Description("角色。User=用户, Assistant=AI助手")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("Role", "角色。User=用户, Assistant=AI助手", "")]
    public String? Role { get => _Role; set { if (OnPropertyChanging("Role", value)) { _Role = value; OnPropertyChanged("Role"); } } }

    private String? _Content;
    /// <summary>内容。Markdown格式文本</summary>
    [DisplayName("内容")]
    [Description("内容。Markdown格式文本")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("Content", "内容。Markdown格式文本", "", ItemType = "markdown", ShowIn = "Auto,-List,-Search")]
    public String? Content { get => _Content; set { if (OnPropertyChanging("Content", value)) { _Content = value; OnPropertyChanged("Content"); } } }

    private String? _ThinkingContent;
    /// <summary>思考内容。role=assistant时存AI推理过程；role=user时仅历史旧数据保留系统上下文快照（新数据改存 SystemHead/SystemMiddle/SystemTail）</summary>
    [DisplayName("思考内容")]
    [Description("思考内容。role=assistant时存AI推理过程；role=user时仅历史旧数据保留系统上下文快照（新数据改存 SystemHead/SystemMiddle/SystemTail）")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("ThinkingContent", "思考内容。role=assistant时存AI推理过程；role=user时仅历史旧数据保留系统上下文快照（新数据改存 SystemHead/SystemMiddle/SystemTail）", "", ItemType = "markdown", ShowIn = "Auto,-List,-Search")]
    public String? ThinkingContent { get => _ThinkingContent; set { if (OnPropertyChanging("ThinkingContent", value)) { _ThinkingContent = value; OnPropertyChanged("ThinkingContent"); } } }

    private String? _SystemHead;
    /// <summary>系统提示词头。role=user时存本轮请求首条 system 最终全文（基础提示词+技能+卡片风格+制品清单+守密指令），用于重建请求</summary>
    [DisplayName("系统提示词头")]
    [Description("系统提示词头。role=user时存本轮请求首条 system 最终全文（基础提示词+技能+卡片风格+制品清单+守密指令），用于重建请求")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("SystemHead", "系统提示词头。role=user时存本轮请求首条 system 最终全文（基础提示词+技能+卡片风格+制品清单+守密指令），用于重建请求", "", ItemType = "markdown", ShowIn = "Auto,-List,-Search")]
    public String? SystemHead { get => _SystemHead; set { if (OnPropertyChanging("SystemHead", value)) { _SystemHead = value; OnPropertyChanged("SystemHead"); } } }

    private String? _SystemMiddle;
    /// <summary>系统提示词中段。role=user时存头部与历史之间的 system 段（压缩摘要+durable context），按请求顺序拼接</summary>
    [DisplayName("系统提示词中段")]
    [Description("系统提示词中段。role=user时存头部与历史之间的 system 段（压缩摘要+durable context），按请求顺序拼接")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("SystemMiddle", "系统提示词中段。role=user时存头部与历史之间的 system 段（压缩摘要+durable context），按请求顺序拼接", "", ItemType = "markdown", ShowIn = "Auto,-List,-Search")]
    public String? SystemMiddle { get => _SystemMiddle; set { if (OnPropertyChanging("SystemMiddle", value)) { _SystemMiddle = value; OnPropertyChanged("SystemMiddle"); } } }

    private String? _SystemTail;
    /// <summary>系统提示词尾。role=user时存本轮请求末尾 system 全文（记忆/知识/痛觉/任务恢复/工具目录/三明治引导）</summary>
    [DisplayName("系统提示词尾")]
    [Description("系统提示词尾。role=user时存本轮请求末尾 system 全文（记忆/知识/痛觉/任务恢复/工具目录/三明治引导）")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("SystemTail", "系统提示词尾。role=user时存本轮请求末尾 system 全文（记忆/知识/痛觉/任务恢复/工具目录/三明治引导）", "", ItemType = "markdown", ShowIn = "Auto,-List,-Search")]
    public String? SystemTail { get => _SystemTail; set { if (OnPropertyChanging("SystemTail", value)) { _SystemTail = value; OnPropertyChanged("SystemTail"); } } }

    private String? _Tools;
    /// <summary>工具定义。role=user时存本轮实际注入的工具定义 JSON（OpenAI tools 数组），用于重建请求</summary>
    [DisplayName("工具定义")]
    [Description("工具定义。role=user时存本轮实际注入的工具定义 JSON（OpenAI tools 数组），用于重建请求")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("Tools", "工具定义。role=user时存本轮实际注入的工具定义 JSON（OpenAI tools 数组），用于重建请求", "", ItemType = "json", ShowIn = "Auto,-List,-Search")]
    public String? Tools { get => _Tools; set { if (OnPropertyChanging("Tools", value)) { _Tools = value; OnPropertyChanged("Tools"); } } }

    private String? _ContextMeta;
    /// <summary>请求元数据。JSON：版本、头/中/尾/工具哈希、历史消息Id、压缩/截断标记、模型参数、分段来源</summary>
    [DisplayName("请求元数据")]
    [Description("请求元数据。JSON：版本、头/中/尾/工具哈希、历史消息Id、压缩/截断标记、模型参数、分段来源")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("ContextMeta", "请求元数据。JSON：版本、头/中/尾/工具哈希、历史消息Id、压缩/截断标记、模型参数、分段来源", "", ItemType = "json", ShowIn = "Auto,-List,-Search")]
    public String? ContextMeta { get => _ContextMeta; set { if (OnPropertyChanging("ContextMeta", value)) { _ContextMeta = value; OnPropertyChanged("ContextMeta"); } } }

    private String? _SystemSections;
    /// <summary>系统提示词段状态。role=assistant时存本轮提交的命名段完整状态 JSON，用于下一轮计算历史内 system 增量</summary>
    [DisplayName("系统提示词段状态")]
    [Description("系统提示词段状态。role=assistant时存本轮提交的命名段完整状态 JSON，用于下一轮计算历史内 system 增量")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("SystemSections", "系统提示词段状态。role=assistant时存本轮提交的命名段完整状态 JSON，用于下一轮计算历史内 system 增量", "", ItemType = "json", ShowIn = "Auto,-List,-Search")]
    public String? SystemSections { get => _SystemSections; set { if (OnPropertyChanging("SystemSections", value)) { _SystemSections = value; OnPropertyChanged("SystemSections"); } } }

    private NewLife.AI.Models.ThinkingMode _ThinkingMode;
    /// <summary>思考模式。Auto=0自动, Think=1思考, Fast=2快速</summary>
    [DisplayName("思考模式")]
    [Description("思考模式。Auto=0自动, Think=1思考, Fast=2快速")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ThinkingMode", "思考模式。Auto=0自动, Think=1思考, Fast=2快速", "")]
    public NewLife.AI.Models.ThinkingMode ThinkingMode { get => _ThinkingMode; set { if (OnPropertyChanging("ThinkingMode", value)) { _ThinkingMode = value; OnPropertyChanged("ThinkingMode"); } } }

    private String? _Attachments;
    /// <summary>附件列表。存储魔方附件ID数组</summary>
    [DisplayName("附件列表")]
    [Description("附件列表。存储魔方附件ID数组")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("Attachments", "附件列表。存储魔方附件ID数组", "", ShowIn = "Auto,-List,-Search")]
    public String? Attachments { get => _Attachments; set { if (OnPropertyChanging("Attachments", value)) { _Attachments = value; OnPropertyChanged("Attachments"); } } }

    private String? _SkillNames;
    /// <summary>技能列表。本轮激活的技能名称，多个逗号分隔</summary>
    [DisplayName("技能列表")]
    [Description("技能列表。本轮激活的技能名称，多个逗号分隔")]
    [DataObjectField(false, false, true, 2000)]
    [BindColumn("SkillNames", "技能列表。本轮激活的技能名称，多个逗号分隔", "")]
    public String? SkillNames { get => _SkillNames; set { if (OnPropertyChanging("SkillNames", value)) { _SkillNames = value; OnPropertyChanged("SkillNames"); } } }

    private String? _ToolNames;
    /// <summary>工具列表。role=user时记录本轮可用工具名（逗号分隔）；role=assistant时记录实际调用的工具名（逗号分隔）</summary>
    [DisplayName("工具列表")]
    [Description("工具列表。role=user时记录本轮可用工具名（逗号分隔）；role=assistant时记录实际调用的工具名（逗号分隔）")]
    [DataObjectField(false, false, true, 2000)]
    [BindColumn("ToolNames", "工具列表。role=user时记录本轮可用工具名（逗号分隔）；role=assistant时记录实际调用的工具名（逗号分隔）", "")]
    public String? ToolNames { get => _ToolNames; set { if (OnPropertyChanging("ToolNames", value)) { _ToolNames = value; OnPropertyChanged("ToolNames"); } } }

    private String? _ToolCalls;
    /// <summary>工具调用。role=assistant时存实际调用链路ToolCallDto[]（含入参Arguments和执行结果Result）</summary>
    [DisplayName("工具调用")]
    [Description("工具调用。role=assistant时存实际调用链路ToolCallDto[]（含入参Arguments和执行结果Result）")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("ToolCalls", "工具调用。role=assistant时存实际调用链路ToolCallDto[]（含入参Arguments和执行结果Result）", "", ShowIn = "Auto,-List,-Search")]
    public String? ToolCalls { get => _ToolCalls; set { if (OnPropertyChanging("ToolCalls", value)) { _ToolCalls = value; OnPropertyChanged("ToolCalls"); } } }

    private String? _ServerToolCalls;
    /// <summary>服务端工具。role=assistant时存服务商返回的server_tool_calls原始JSON（含signature），多轮对话原样回传</summary>
    [DisplayName("服务端工具")]
    [Description("服务端工具。role=assistant时存服务商返回的server_tool_calls原始JSON（含signature），多轮对话原样回传")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("ServerToolCalls", "服务端工具。role=assistant时存服务商返回的server_tool_calls原始JSON（含signature），多轮对话原样回传", "", ShowIn = "Auto,-List,-Search")]
    public String? ServerToolCalls { get => _ServerToolCalls; set { if (OnPropertyChanging("ServerToolCalls", value)) { _ServerToolCalls = value; OnPropertyChanged("ServerToolCalls"); } } }

    private String? _ModelName;
    /// <summary>模型名称。实际使用的模型编码，方便回溯</summary>
    [DisplayName("模型名称")]
    [Description("模型名称。实际使用的模型编码，方便回溯")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("ModelName", "模型名称。实际使用的模型编码，方便回溯", "")]
    public String? ModelName { get => _ModelName; set { if (OnPropertyChanging("ModelName", value)) { _ModelName = value; OnPropertyChanged("ModelName"); } } }

    private Int32 _MaxTokens;
    /// <summary>最大Token数。本次请求的最大生成Token数限制</summary>
    [DisplayName("最大Token数")]
    [Description("最大Token数。本次请求的最大生成Token数限制")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("MaxTokens", "最大Token数。本次请求的最大生成Token数限制", "")]
    public Int32 MaxTokens { get => _MaxTokens; set { if (OnPropertyChanging("MaxTokens", value)) { _MaxTokens = value; OnPropertyChanged("MaxTokens"); } } }

    private Double _Temperature;
    /// <summary>温度。本次请求的采样温度参数</summary>
    [DisplayName("温度")]
    [Description("温度。本次请求的采样温度参数")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Temperature", "温度。本次请求的采样温度参数", "")]
    public Double Temperature { get => _Temperature; set { if (OnPropertyChanging("Temperature", value)) { _Temperature = value; OnPropertyChanged("Temperature"); } } }

    private String? _FinishReason;
    /// <summary>完成原因。stop=正常结束/length=截断/tool_calls=工具调用/error=异常</summary>
    [DisplayName("完成原因")]
    [Description("完成原因。stop=正常结束/length=截断/tool_calls=工具调用/error=异常")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("FinishReason", "完成原因。stop=正常结束/length=截断/tool_calls=工具调用/error=异常", "")]
    public String? FinishReason { get => _FinishReason; set { if (OnPropertyChanging("FinishReason", value)) { _FinishReason = value; OnPropertyChanged("FinishReason"); } } }

    private Int32 _InputTokens;
    /// <summary>输入Token数</summary>
    [DisplayName("输入Token数")]
    [Description("输入Token数")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("InputTokens", "输入Token数", "")]
    public Int32 InputTokens { get => _InputTokens; set { if (OnPropertyChanging("InputTokens", value)) { _InputTokens = value; OnPropertyChanged("InputTokens"); } } }

    private Int32 _OutputTokens;
    /// <summary>输出Token数</summary>
    [DisplayName("输出Token数")]
    [Description("输出Token数")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("OutputTokens", "输出Token数", "")]
    public Int32 OutputTokens { get => _OutputTokens; set { if (OnPropertyChanging("OutputTokens", value)) { _OutputTokens = value; OnPropertyChanged("OutputTokens"); } } }

    private Int32 _TotalTokens;
    /// <summary>总Token数</summary>
    [DisplayName("总Token数")]
    [Description("总Token数")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("TotalTokens", "总Token数", "")]
    public Int32 TotalTokens { get => _TotalTokens; set { if (OnPropertyChanging("TotalTokens", value)) { _TotalTokens = value; OnPropertyChanged("TotalTokens"); } } }

    private Int32 _ElapsedMs;
    /// <summary>耗时。毫秒</summary>
    [DisplayName("耗时")]
    [Description("耗时。毫秒")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ElapsedMs", "耗时。毫秒", "")]
    public Int32 ElapsedMs { get => _ElapsedMs; set { if (OnPropertyChanging("ElapsedMs", value)) { _ElapsedMs = value; OnPropertyChanged("ElapsedMs"); } } }

    private NewLife.AI.Models.FeedbackType _FeedbackType;
    /// <summary>反馈类型。None=0无反馈, Like=1点赞, Dislike=2点踩</summary>
    [DisplayName("反馈类型")]
    [Description("反馈类型。None=0无反馈, Like=1点赞, Dislike=2点踩")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("FeedbackType", "反馈类型。None=0无反馈, Like=1点赞, Dislike=2点踩", "")]
    public NewLife.AI.Models.FeedbackType FeedbackType { get => _FeedbackType; set { if (OnPropertyChanging("FeedbackType", value)) { _FeedbackType = value; OnPropertyChanged("FeedbackType"); } } }

    private String? _FeedbackReason;
    /// <summary>反馈原因。点踩时的具体原因，可多选逗号分隔，或用户自定义输入</summary>
    [DisplayName("反馈原因")]
    [Description("反馈原因。点踩时的具体原因，可多选逗号分隔，或用户自定义输入")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("FeedbackReason", "反馈原因。点踩时的具体原因，可多选逗号分隔，或用户自定义输入", "")]
    public String? FeedbackReason { get => _FeedbackReason; set { if (OnPropertyChanging("FeedbackReason", value)) { _FeedbackReason = value; OnPropertyChanged("FeedbackReason"); } } }

    private NewLife.AI.Turns.TurnStatus _TurnStatus;
    /// <summary>轮次状态。0进行中/1已完成/2失败/3取消；只有助手消息承载本轮状态</summary>
    [DisplayName("轮次状态")]
    [Description("轮次状态。0进行中/1已完成/2失败/3取消；只有助手消息承载本轮状态")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("TurnStatus", "轮次状态。0进行中/1已完成/2失败/3取消；只有助手消息承载本轮状态", "", DefaultValue = "1")]
    public NewLife.AI.Turns.TurnStatus TurnStatus { get => _TurnStatus; set { if (OnPropertyChanging("TurnStatus", value)) { _TurnStatus = value; OnPropertyChanged("TurnStatus"); } } }

    private String? _ClientRequestId;
    /// <summary>客户端请求编号。同一会话内用于幂等去重</summary>
    [DisplayName("客户端请求编号")]
    [Description("客户端请求编号。同一会话内用于幂等去重")]
    [DataObjectField(false, false, true, 64)]
    [BindColumn("ClientRequestId", "客户端请求编号。同一会话内用于幂等去重", "")]
    public String? ClientRequestId { get => _ClientRequestId; set { if (OnPropertyChanging("ClientRequestId", value)) { _ClientRequestId = value; OnPropertyChanged("ClientRequestId"); } } }

    private String? _ErrorCode;
    /// <summary>错误码。本轮失败或取消时的原因码</summary>
    [DisplayName("错误码")]
    [Description("错误码。本轮失败或取消时的原因码")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("ErrorCode", "错误码。本轮失败或取消时的原因码", "")]
    public String? ErrorCode { get => _ErrorCode; set { if (OnPropertyChanging("ErrorCode", value)) { _ErrorCode = value; OnPropertyChanged("ErrorCode"); } } }

    private DateTime _UpdateTime;
    /// <summary>更新时间</summary>
    [Category("扩展")]
    [DisplayName("更新时间")]
    [Description("更新时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("UpdateTime", "更新时间", "")]
    public DateTime UpdateTime { get => _UpdateTime; set { if (OnPropertyChanging("UpdateTime", value)) { _UpdateTime = value; OnPropertyChanged("UpdateTime"); } } }

    private Boolean _Enable;
    /// <summary>启用。false表示已删除/停用，不参与历史上下文构建</summary>
    [DisplayName("启用")]
    [Description("启用。false表示已删除/停用，不参与历史上下文构建")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Enable", "启用。false表示已删除/停用，不参与历史上下文构建", "", DefaultValue = "true")]
    public Boolean Enable { get => _Enable; set { if (OnPropertyChanging("Enable", value)) { _Enable = value; OnPropertyChanged("Enable"); } } }

    private String? _TraceId;
    /// <summary>链路。方便问题排查</summary>
    [Category("扩展")]
    [DisplayName("链路")]
    [Description("链路。方便问题排查")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("TraceId", "链路。方便问题排查", "")]
    public String? TraceId { get => _TraceId; set { if (OnPropertyChanging("TraceId", value)) { _TraceId = value; OnPropertyChanged("TraceId"); } } }

    private Int32 _CreateUserID;
    /// <summary>创建用户</summary>
    [Category("扩展")]
    [DisplayName("创建用户")]
    [Description("创建用户")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("CreateUserID", "创建用户", "")]
    public Int32 CreateUserID { get => _CreateUserID; set { if (OnPropertyChanging("CreateUserID", value)) { _CreateUserID = value; OnPropertyChanged("CreateUserID"); } } }

    private String? _CreateIP;
    /// <summary>创建地址</summary>
    [Category("扩展")]
    [DisplayName("创建地址")]
    [Description("创建地址")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("CreateIP", "创建地址", "")]
    public String? CreateIP { get => _CreateIP; set { if (OnPropertyChanging("CreateIP", value)) { _CreateIP = value; OnPropertyChanged("CreateIP"); } } }

    private DateTime _CreateTime;
    /// <summary>创建时间</summary>
    [Category("扩展")]
    [DisplayName("创建时间")]
    [Description("创建时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("CreateTime", "创建时间", "")]
    public DateTime CreateTime { get => _CreateTime; set { if (OnPropertyChanging("CreateTime", value)) { _CreateTime = value; OnPropertyChanged("CreateTime"); } } }
    #endregion

    #region 获取/设置 字段值
    /// <summary>获取/设置 字段值</summary>
    /// <param name="name">字段名</param>
    /// <returns></returns>
    public override Object? this[String name]
    {
        get => name switch
        {
            "Id" => _Id,
            "ConversationId" => _ConversationId,
            "Role" => _Role,
            "Content" => _Content,
            "ThinkingContent" => _ThinkingContent,
            "SystemHead" => _SystemHead,
            "SystemMiddle" => _SystemMiddle,
            "SystemTail" => _SystemTail,
            "Tools" => _Tools,
            "ContextMeta" => _ContextMeta,
            "SystemSections" => _SystemSections,
            "ThinkingMode" => _ThinkingMode,
            "Attachments" => _Attachments,
            "SkillNames" => _SkillNames,
            "ToolNames" => _ToolNames,
            "ToolCalls" => _ToolCalls,
            "ServerToolCalls" => _ServerToolCalls,
            "ModelName" => _ModelName,
            "MaxTokens" => _MaxTokens,
            "Temperature" => _Temperature,
            "FinishReason" => _FinishReason,
            "InputTokens" => _InputTokens,
            "OutputTokens" => _OutputTokens,
            "TotalTokens" => _TotalTokens,
            "ElapsedMs" => _ElapsedMs,
            "FeedbackType" => _FeedbackType,
            "FeedbackReason" => _FeedbackReason,
            "TurnStatus" => _TurnStatus,
            "ClientRequestId" => _ClientRequestId,
            "ErrorCode" => _ErrorCode,
            "UpdateTime" => _UpdateTime,
            "Enable" => _Enable,
            "TraceId" => _TraceId,
            "CreateUserID" => _CreateUserID,
            "CreateIP" => _CreateIP,
            "CreateTime" => _CreateTime,
            _ => base[name]
        };
        set
        {
            switch (name)
            {
                case "Id": _Id = value.ToLong(); break;
                case "ConversationId": _ConversationId = value.ToLong(); break;
                case "Role": _Role = value?.ToString(); break;
                case "Content": _Content = value?.ToString(); break;
                case "ThinkingContent": _ThinkingContent = value?.ToString(); break;
                case "SystemHead": _SystemHead = value?.ToString(); break;
                case "SystemMiddle": _SystemMiddle = value?.ToString(); break;
                case "SystemTail": _SystemTail = value?.ToString(); break;
                case "Tools": _Tools = value?.ToString(); break;
                case "ContextMeta": _ContextMeta = value?.ToString(); break;
                case "SystemSections": _SystemSections = value?.ToString(); break;
                case "ThinkingMode": _ThinkingMode = (NewLife.AI.Models.ThinkingMode)value.ToInt(); break;
                case "Attachments": _Attachments = value?.ToString(); break;
                case "SkillNames": _SkillNames = value?.ToString(); break;
                case "ToolNames": _ToolNames = value?.ToString(); break;
                case "ToolCalls": _ToolCalls = value?.ToString(); break;
                case "ServerToolCalls": _ServerToolCalls = value?.ToString(); break;
                case "ModelName": _ModelName = value?.ToString(); break;
                case "MaxTokens": _MaxTokens = value.ToInt(); break;
                case "Temperature": _Temperature = value.ToDouble(); break;
                case "FinishReason": _FinishReason = value?.ToString(); break;
                case "InputTokens": _InputTokens = value.ToInt(); break;
                case "OutputTokens": _OutputTokens = value.ToInt(); break;
                case "TotalTokens": _TotalTokens = value.ToInt(); break;
                case "ElapsedMs": _ElapsedMs = value.ToInt(); break;
                case "FeedbackType": _FeedbackType = (NewLife.AI.Models.FeedbackType)value.ToInt(); break;
                case "FeedbackReason": _FeedbackReason = value?.ToString(); break;
                case "TurnStatus": _TurnStatus = (NewLife.AI.Turns.TurnStatus)value.ToInt(); break;
                case "ClientRequestId": _ClientRequestId = value?.ToString(); break;
                case "ErrorCode": _ErrorCode = value?.ToString(); break;
                case "UpdateTime": _UpdateTime = value.ToDateTime(); break;
                case "Enable": _Enable = value.ToBoolean(); break;
                case "TraceId": _TraceId = value?.ToString(); break;
                case "CreateUserID": _CreateUserID = value.ToInt(); break;
                case "CreateIP": _CreateIP = value?.ToString(); break;
                case "CreateTime": _CreateTime = value.ToDateTime(); break;
                default: base[name] = value; break;
            }
        }
    }
    #endregion

    #region 关联映射
    /// <summary>会话</summary>
    [XmlIgnore, IgnoreDataMember, ScriptIgnore]
    public Conversation? Conversation => Extends.Get(nameof(Conversation), k => Conversation.FindById(ConversationId));

    /// <summary>会话</summary>
    [Map(nameof(ConversationId), typeof(Conversation), "Id")]
    public String? Title => Conversation?.ToString();

    #endregion

    #region 扩展查询
    /// <summary>根据会话查找</summary>
    /// <param name="conversationId">会话</param>
    /// <returns>实体列表</returns>
    public static IList<ChatMessage> FindAllByConversationId(Int64 conversationId)
    {
        if (conversationId < 0) return [];

        return FindAll(_.ConversationId == conversationId);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="conversationId">会话。所属会话</param>
    /// <param name="thinkingMode">思考模式。Auto=0自动, Think=1思考, Fast=2快速</param>
    /// <param name="feedbackType">反馈类型。None=0无反馈, Like=1点赞, Dislike=2点踩</param>
    /// <param name="enable">启用。false表示已删除/停用，不参与历史上下文构建</param>
    /// <param name="start">编号开始</param>
    /// <param name="end">编号结束</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<ChatMessage> Search(Int64 conversationId, NewLife.AI.Models.ThinkingMode thinkingMode, NewLife.AI.Models.FeedbackType feedbackType, Boolean? enable, DateTime start, DateTime end, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (conversationId >= 0) exp &= _.ConversationId == conversationId;
        if (thinkingMode >= 0) exp &= _.ThinkingMode == thinkingMode;
        if (feedbackType >= 0) exp &= _.FeedbackType == feedbackType;
        if (enable != null) exp &= _.Enable == enable;
        exp &= _.Id.Between(start, end, Meta.Factory.Snow);
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 数据清理
    /// <summary>清理指定时间段内的数据</summary>
    /// <param name="start">开始时间。未指定时清理小于指定时间的所有数据</param>
    /// <param name="end">结束时间</param>
    /// <param name="maximumRows">最大删除行数。清理历史数据时，避免一次性删除过多导致数据库IO跟不上，0表示所有</param>
    /// <returns>清理行数</returns>
    public static Int32 DeleteWith(DateTime start, DateTime end, Int32 maximumRows = 0)
    {
        return Delete(_.Id.Between(start, end, Meta.Factory.Snow), maximumRows);
    }
    #endregion

    #region 字段名
    /// <summary>取得对话消息字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>编号</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>会话。所属会话</summary>
        public static readonly Field ConversationId = FindByName("ConversationId");

        /// <summary>角色。User=用户, Assistant=AI助手</summary>
        public static readonly Field Role = FindByName("Role");

        /// <summary>内容。Markdown格式文本</summary>
        public static readonly Field Content = FindByName("Content");

        /// <summary>思考内容。role=assistant时存AI推理过程；role=user时仅历史旧数据保留系统上下文快照（新数据改存 SystemHead/SystemMiddle/SystemTail）</summary>
        public static readonly Field ThinkingContent = FindByName("ThinkingContent");

        /// <summary>系统提示词头。role=user时存本轮请求首条 system 最终全文（基础提示词+技能+卡片风格+制品清单+守密指令），用于重建请求</summary>
        public static readonly Field SystemHead = FindByName("SystemHead");

        /// <summary>系统提示词中段。role=user时存头部与历史之间的 system 段（压缩摘要+durable context），按请求顺序拼接</summary>
        public static readonly Field SystemMiddle = FindByName("SystemMiddle");

        /// <summary>系统提示词尾。role=user时存本轮请求末尾 system 全文（记忆/知识/痛觉/任务恢复/工具目录/三明治引导）</summary>
        public static readonly Field SystemTail = FindByName("SystemTail");

        /// <summary>工具定义。role=user时存本轮实际注入的工具定义 JSON（OpenAI tools 数组），用于重建请求</summary>
        public static readonly Field Tools = FindByName("Tools");

        /// <summary>请求元数据。JSON：版本、头/中/尾/工具哈希、历史消息Id、压缩/截断标记、模型参数、分段来源</summary>
        public static readonly Field ContextMeta = FindByName("ContextMeta");

        /// <summary>系统提示词段状态。role=assistant时存本轮提交的命名段完整状态 JSON，用于下一轮计算历史内 system 增量</summary>
        public static readonly Field SystemSections = FindByName("SystemSections");

        /// <summary>思考模式。Auto=0自动, Think=1思考, Fast=2快速</summary>
        public static readonly Field ThinkingMode = FindByName("ThinkingMode");

        /// <summary>附件列表。存储魔方附件ID数组</summary>
        public static readonly Field Attachments = FindByName("Attachments");

        /// <summary>技能列表。本轮激活的技能名称，多个逗号分隔</summary>
        public static readonly Field SkillNames = FindByName("SkillNames");

        /// <summary>工具列表。role=user时记录本轮可用工具名（逗号分隔）；role=assistant时记录实际调用的工具名（逗号分隔）</summary>
        public static readonly Field ToolNames = FindByName("ToolNames");

        /// <summary>工具调用。role=assistant时存实际调用链路ToolCallDto[]（含入参Arguments和执行结果Result）</summary>
        public static readonly Field ToolCalls = FindByName("ToolCalls");

        /// <summary>服务端工具。role=assistant时存服务商返回的server_tool_calls原始JSON（含signature），多轮对话原样回传</summary>
        public static readonly Field ServerToolCalls = FindByName("ServerToolCalls");

        /// <summary>模型名称。实际使用的模型编码，方便回溯</summary>
        public static readonly Field ModelName = FindByName("ModelName");

        /// <summary>最大Token数。本次请求的最大生成Token数限制</summary>
        public static readonly Field MaxTokens = FindByName("MaxTokens");

        /// <summary>温度。本次请求的采样温度参数</summary>
        public static readonly Field Temperature = FindByName("Temperature");

        /// <summary>完成原因。stop=正常结束/length=截断/tool_calls=工具调用/error=异常</summary>
        public static readonly Field FinishReason = FindByName("FinishReason");

        /// <summary>输入Token数</summary>
        public static readonly Field InputTokens = FindByName("InputTokens");

        /// <summary>输出Token数</summary>
        public static readonly Field OutputTokens = FindByName("OutputTokens");

        /// <summary>总Token数</summary>
        public static readonly Field TotalTokens = FindByName("TotalTokens");

        /// <summary>耗时。毫秒</summary>
        public static readonly Field ElapsedMs = FindByName("ElapsedMs");

        /// <summary>反馈类型。None=0无反馈, Like=1点赞, Dislike=2点踩</summary>
        public static readonly Field FeedbackType = FindByName("FeedbackType");

        /// <summary>反馈原因。点踩时的具体原因，可多选逗号分隔，或用户自定义输入</summary>
        public static readonly Field FeedbackReason = FindByName("FeedbackReason");

        /// <summary>轮次状态。0进行中/1已完成/2失败/3取消；只有助手消息承载本轮状态</summary>
        public static readonly Field TurnStatus = FindByName("TurnStatus");

        /// <summary>客户端请求编号。同一会话内用于幂等去重</summary>
        public static readonly Field ClientRequestId = FindByName("ClientRequestId");

        /// <summary>错误码。本轮失败或取消时的原因码</summary>
        public static readonly Field ErrorCode = FindByName("ErrorCode");

        /// <summary>更新时间</summary>
        public static readonly Field UpdateTime = FindByName("UpdateTime");

        /// <summary>启用。false表示已删除/停用，不参与历史上下文构建</summary>
        public static readonly Field Enable = FindByName("Enable");

        /// <summary>链路。方便问题排查</summary>
        public static readonly Field TraceId = FindByName("TraceId");

        /// <summary>创建用户</summary>
        public static readonly Field CreateUserID = FindByName("CreateUserID");

        /// <summary>创建地址</summary>
        public static readonly Field CreateIP = FindByName("CreateIP");

        /// <summary>创建时间</summary>
        public static readonly Field CreateTime = FindByName("CreateTime");

        static Field FindByName(String name) => Meta.Table.FindByName(name)!;
    }

    /// <summary>取得对话消息字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>编号</summary>
        public const String Id = "Id";

        /// <summary>会话。所属会话</summary>
        public const String ConversationId = "ConversationId";

        /// <summary>角色。User=用户, Assistant=AI助手</summary>
        public const String Role = "Role";

        /// <summary>内容。Markdown格式文本</summary>
        public const String Content = "Content";

        /// <summary>思考内容。role=assistant时存AI推理过程；role=user时仅历史旧数据保留系统上下文快照（新数据改存 SystemHead/SystemMiddle/SystemTail）</summary>
        public const String ThinkingContent = "ThinkingContent";

        /// <summary>系统提示词头。role=user时存本轮请求首条 system 最终全文（基础提示词+技能+卡片风格+制品清单+守密指令），用于重建请求</summary>
        public const String SystemHead = "SystemHead";

        /// <summary>系统提示词中段。role=user时存头部与历史之间的 system 段（压缩摘要+durable context），按请求顺序拼接</summary>
        public const String SystemMiddle = "SystemMiddle";

        /// <summary>系统提示词尾。role=user时存本轮请求末尾 system 全文（记忆/知识/痛觉/任务恢复/工具目录/三明治引导）</summary>
        public const String SystemTail = "SystemTail";

        /// <summary>工具定义。role=user时存本轮实际注入的工具定义 JSON（OpenAI tools 数组），用于重建请求</summary>
        public const String Tools = "Tools";

        /// <summary>请求元数据。JSON：版本、头/中/尾/工具哈希、历史消息Id、压缩/截断标记、模型参数、分段来源</summary>
        public const String ContextMeta = "ContextMeta";

        /// <summary>系统提示词段状态。role=assistant时存本轮提交的命名段完整状态 JSON，用于下一轮计算历史内 system 增量</summary>
        public const String SystemSections = "SystemSections";

        /// <summary>思考模式。Auto=0自动, Think=1思考, Fast=2快速</summary>
        public const String ThinkingMode = "ThinkingMode";

        /// <summary>附件列表。存储魔方附件ID数组</summary>
        public const String Attachments = "Attachments";

        /// <summary>技能列表。本轮激活的技能名称，多个逗号分隔</summary>
        public const String SkillNames = "SkillNames";

        /// <summary>工具列表。role=user时记录本轮可用工具名（逗号分隔）；role=assistant时记录实际调用的工具名（逗号分隔）</summary>
        public const String ToolNames = "ToolNames";

        /// <summary>工具调用。role=assistant时存实际调用链路ToolCallDto[]（含入参Arguments和执行结果Result）</summary>
        public const String ToolCalls = "ToolCalls";

        /// <summary>服务端工具。role=assistant时存服务商返回的server_tool_calls原始JSON（含signature），多轮对话原样回传</summary>
        public const String ServerToolCalls = "ServerToolCalls";

        /// <summary>模型名称。实际使用的模型编码，方便回溯</summary>
        public const String ModelName = "ModelName";

        /// <summary>最大Token数。本次请求的最大生成Token数限制</summary>
        public const String MaxTokens = "MaxTokens";

        /// <summary>温度。本次请求的采样温度参数</summary>
        public const String Temperature = "Temperature";

        /// <summary>完成原因。stop=正常结束/length=截断/tool_calls=工具调用/error=异常</summary>
        public const String FinishReason = "FinishReason";

        /// <summary>输入Token数</summary>
        public const String InputTokens = "InputTokens";

        /// <summary>输出Token数</summary>
        public const String OutputTokens = "OutputTokens";

        /// <summary>总Token数</summary>
        public const String TotalTokens = "TotalTokens";

        /// <summary>耗时。毫秒</summary>
        public const String ElapsedMs = "ElapsedMs";

        /// <summary>反馈类型。None=0无反馈, Like=1点赞, Dislike=2点踩</summary>
        public const String FeedbackType = "FeedbackType";

        /// <summary>反馈原因。点踩时的具体原因，可多选逗号分隔，或用户自定义输入</summary>
        public const String FeedbackReason = "FeedbackReason";

        /// <summary>轮次状态。0进行中/1已完成/2失败/3取消；只有助手消息承载本轮状态</summary>
        public const String TurnStatus = "TurnStatus";

        /// <summary>客户端请求编号。同一会话内用于幂等去重</summary>
        public const String ClientRequestId = "ClientRequestId";

        /// <summary>错误码。本轮失败或取消时的原因码</summary>
        public const String ErrorCode = "ErrorCode";

        /// <summary>更新时间</summary>
        public const String UpdateTime = "UpdateTime";

        /// <summary>启用。false表示已删除/停用，不参与历史上下文构建</summary>
        public const String Enable = "Enable";

        /// <summary>链路。方便问题排查</summary>
        public const String TraceId = "TraceId";

        /// <summary>创建用户</summary>
        public const String CreateUserID = "CreateUserID";

        /// <summary>创建地址</summary>
        public const String CreateIP = "CreateIP";

        /// <summary>创建时间</summary>
        public const String CreateTime = "CreateTime";
    }
    #endregion
}
