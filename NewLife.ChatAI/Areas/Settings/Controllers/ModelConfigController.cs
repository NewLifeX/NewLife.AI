using NewLife.ChatAI.Entity;
using NewLife.Cube;
using NewLife.Web;
using XCode.Membership;

namespace NewLife.ChatAI.Areas.Settings.Controllers;

/// <summary>模型配置。后端接入的大语言模型，关联到具体的提供商实例</summary>
[Menu(560, false, Icon = "fa-table", LastUpdate = "20261231")]
[SettingsArea]
public class ModelConfigController : EntityController<ModelConfig>
{
    static ModelConfigController()
    {
        //LogOnChange = true;

        ListFields.RemoveField("Code", "MaxOutputTokens", "UpstreamModel", "ReasoningEfforts", "PriceTiers", "RoleIds", "DepartmentIds", "RoleNames", "DepartmentNames", "ModelTime", "Locked");
        ListFields.RemoveCreateField().RemoveRemarkField();

        {
            var df = AddFormFields.AddDataField("RoleIds", "RoleNames");
            df.DataSource = entity => Role.FindAllWithCache().Where(x => x.Enable).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToDictionary(e => e.Id, e => e.Name);
            AddFormFields.RemoveField("RoleNames");
        }
        {
            var df = EditFormFields.AddDataField("RoleIds", "RoleNames");
            df.DataSource = entity => Role.FindAllWithCache().Where(x => x.Enable).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToDictionary(e => e.Id, e => e.Name);
            EditFormFields.RemoveField("RoleNames");
        }
        {
            var df = AddFormFields.AddDataField("DepartmentIds", "DepartmentNames");
            df.DataSource = entity => Department.FindAllWithCache().Where(x => x.Enable).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToDictionary(e => e.Id, e => e.Name);
            AddFormFields.RemoveField("DepartmentNames");
        }
        {
            var df = EditFormFields.AddDataField("DepartmentIds", "DepartmentNames");
            df.DataSource = entity => Department.FindAllWithCache().Where(x => x.Enable).OrderByDescending(e => e.Sort).ThenByDescending(e => e.Id).ToDictionary(e => e.Id, e => e.Name);
            EditFormFields.RemoveField("DepartmentNames");
        }
    }

    /// <summary>高级搜索。列表页查询、导出Excel、导出Json、分享页等使用</summary>
    /// <param name="p">分页器。包含分页排序参数，以及Http请求参数</param>
    /// <returns></returns>
    protected override IEnumerable<ModelConfig> Search(Pager p)
    {
        var providerId = p["providerId"].ToInt(-1);
        var code = p["code"];
        var supportThinking = p["supportThinking"]?.ToBoolean();
        var supportFunction = p["supportFunction"]?.ToBoolean();
        var supportVision = p["supportVision"]?.ToBoolean();
        var supportAudio = p["supportAudio"]?.ToBoolean();
        var supportImage = p["supportImage"]?.ToBoolean();
        var supportVideo = p["supportVideo"]?.ToBoolean();
        var enable = p["enable"]?.ToBoolean();

        var start = p["dtStart"].ToDateTime();
        var end = p["dtEnd"].ToDateTime();

        return ModelConfig.Search(providerId, code, supportThinking, supportFunction, supportVision, supportAudio, supportImage, supportVideo, enable, start, end, p["Q"], p);
    }
}