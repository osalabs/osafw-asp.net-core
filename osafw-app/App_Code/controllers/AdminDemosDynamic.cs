// Demo Dynamic Admin controller
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2023 Oleg Savchuk www.osalabs.com

namespace osafw;

public class AdminDemosDynamicController : FwDynamicController
{
    public static new int access_level = Users.ACL_MANAGER;

    protected Demos model = null!;

    public override void init(FW fw)
    {
        base.init(fw);
        // use if config doesn't contains model name
        // model = fw.model<Demos>();
        // model0 = model;

        base_url = "/Admin/DemosDynamic";
        this.loadControllerConfig();
        model = model0 as Demos ?? throw new FwConfigUndefinedModelException();
        db = model.getDB(); // model-based controller works with model's db

        model_related = fw.model<DemoDicts>();
        is_userlists = true;
        is_activity_logs = true;  //enable work with activity_logs (comments, history)

        // override sortmap for additional computed fields
        // allow sorting by display-friendly date to map to real DB field
        list_sortmap["fdate_pop_str"] = "fdate_pop";
    }

    #region DemoOnly
    /// <summary>Clears the optional parent category filter when the demo's empty option is selected.</summary>
    public override FwList prepareShowFormFields(FwDict item, FwDict ps)
    {
        if (item["parent_demo_dicts_id"] is "")
            item.Remove("parent_demo_dicts_id");

        return base.prepareShowFormFields(item, ps);
    }

    public override void Validate(int id, FwDict item)
    {
        base.Validate(id, item);
        var title = item["iname"].toStr();
        if (title == "validation-error" || title == "validation-both")
            addFormError("iname", message: fw.parsePageInstance().langMap("Demo error: choose a different title."));

        if (title == "validation-warning")
            addFormWarning("iname", message: fw.parsePageInstance().langMap("Demo warning: review this title."));
        else if (title == "validation-both")
            addFormWarning("email", message: fw.parsePageInstance().langMap("Demo warning: review this email address."));
    }
    #endregion
}
