// Activity Logs controller
// used only for:
// - accept post and save new user comments/notes or custom events
// - redirect back to entity page
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2024 Oleg Savchuk www.osalabs.com

using System;

namespace osafw;

public class AdminActivityLogsController : FwController
{
    public static new int access_level = Users.ACL_MEMBER; // projects may lower this to allow visitor comments

    protected const string COMMENT_ENTITY_ALLOWLIST = "demos";

    protected FwActivityLogs model = null!;

    public override void init(FW fw)
    {
        base.init(fw);
        model = fw.model<FwActivityLogs>();
        model0 = model;

        base_url = "/Admin/ActivityLogs";
        db = model.getDB();

        required_fields = "log_type entity item_id";
        save_fields = "reply_id item_id idate idesc";

        //set default return url just for the case
        if (Utils.isEmpty(return_url))
            return_url = fw.settings.read("LOGGED_DEFAULT_URL");
    }

    public virtual FwDict? IndexAction()
    {
        //if error - save it to flash as we doing redirect
        if (!Utils.isEmpty(fw.G["err_msg"]))
        {
            fw.flash("error", fw.G["err_msg"]!);
            var formErrors = fw.getFormErrors();
            if (formErrors.Count > 0) logger(formErrors);
        }
        fw.redirect(return_url);
        return null;
    }

    //save new comment/note or custom event
    //requires
    public virtual FwDict? SaveAction(int id = 0)
    {
        route_onerror = FW.ACTION_INDEX;

        checkReadOnly();
        if (id != 0)
            throw new AuthException("Activity log comments cannot be updated");

        if (isRefreshOnlyRequest())
        {
            fw.routeRedirect(FW.ACTION_SHOW_FORM, [id]);
            return null;
        }

        FwDict item = reqh("item");
        var success = true;
        var is_new = (id == 0);

        Validate(id, item);
        // load old record if necessary
        // var itemOld = model0.one(id);

        FwDict itemdb = FormUtils.filter(item, this.save_fields);
        FormUtils.filterCheckboxes(itemdb, item, save_fields_checkboxes, isPatch());

        //for new items - convert log_type and entity to ids
        if (is_new)
        {
            var log_type = fw.model<FwLogTypes>().oneByIcode(item["log_type"].toStr());
            if (log_type.Count == 0 || log_type["itype"].toInt() != FwLogTypes.ITYPE_USER)
                throw new UserException("Invalid log_type");

            var fwentity = fw.model<FwEntities>().oneByIcode(item["entity"].toStr());
            if (fwentity.Count == 0)
                throw new UserException("Invalid entity");
            // TODO Customize - check if entity is allowed for this log_type
            checkCommentTargetAccess(fwentity["icode"].toStr(), item["item_id"].toInt());

            itemdb["log_types_id"] = log_type["id"];
            itemdb["fwentities_id"] = fwentity["id"];
        }

        if (!Utils.isDate(itemdb["idate"]))
            itemdb["idate"] = DB.NOW; //if no date specified - use current date
        itemdb["users_id"] = fw.userId > 0 ? fw.userId : null; // always derive author from session

        id = this.modelAddOrUpdate(id, itemdb);

        return this.afterSave(success, id, is_new);
    }

    public virtual void Validate(int id, FwDict item)
    {
        bool result = this.validateRequired(id, item, this.required_fields);

        // comment or user event should be related to some item
        if (result && item["item_id"].toInt() == 0)
            addFormError(string.Empty, "REQUIRED");

        // Optional rule for applications that require a note on every new event.
        // if (result && id == 0 && string.IsNullOrWhiteSpace(item["idesc"].toStr()))
        //     addFormError("idesc", "REQUIRED");

        this.validateCheckResult();
    }

    /// <summary>
    /// Requires view access to the object that receives a user comment.
    /// </summary>
    protected virtual void checkCommentTargetAccess(string entityIcode, int itemId)
    {
        var targetModelName = DevEntityBuilder.tablenameToModel(Utils.name2fw(entityIcode));
        FwModel targetModel;
        try
        {
            targetModel = fw.model(targetModelName);
        }
        catch (Exception ex) when (ex is ApplicationException || ex is InvalidOperationException)
        {
            throw new AuthException("Access Denied. Cannot comment on this record");
        }

        var target = targetModel.one(itemId);
        if (target.Count == 0)
            throw new AuthException("Access Denied. Cannot comment on this record");

        try
        {
            targetModel.checkAccess(itemId, Permissions.PERMISSION_VIEW);
            return;
        }
        catch (NotImplementedException)
        {
            if (Utils.qh(COMMENT_ENTITY_ALLOWLIST).ContainsKey(entityIcode))
                return;
        }

        throw new AuthException("Access Denied. Cannot comment on this record");
    }

}
