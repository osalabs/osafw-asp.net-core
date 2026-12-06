// Admin Att controller
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2021 Oleg Savchuk www.osalabs.com

namespace osafw;

public class AdminAttController : FwAdminController
{
    public static new int access_level = Users.ACL_MANAGER;

    protected Att model = null!;

    public override void init(FW fw)
    {
        base.init(fw);
        model = fw.model<Att>();
        model0 = model;

        base_url = "/Admin/Att"; // base url for the controller
        required_fields = "iname"; // default required fields, space-separated
        save_fields = "fwentities_id item_id att_categories_id iname status";

        search_fields = "!id iname fname";
        list_sortdef = "iname asc";
        list_sortmap = Utils.qh("id|id iname|iname add_time|add_time fsize|fsize ext|ext category|att_categories_id status|status");
    }

    private bool hasPostedFile()
    {
        var files = fw.request?.Form?.Files;
        return files != null && files.Count > 0 && files[0] != null && files[0].Length > 0;
    }

    public override void checkAccess()
    {
        // add custom actions to permissions mapping
        access_actions_to_permissions = new() {
            { "Select", Permissions.PERMISSION_LIST },
        };
        base.checkAccess();

        var action = fw.route.action;
        var permission = action switch
        {
            FW.ACTION_SAVE or FW.ACTION_SHOW_FORM or "RestoreDeleted" => Permissions.PERMISSION_EDIT,
            FW.ACTION_DELETE => Permissions.PERMISSION_DELETE,
            _ => Att.ACCESS_ACTION_VIEW
        };
        var id = fw.route.id.toInt();
        if (id > 0)
            model.checkAccess(model.one(id), permission);

        if (action == "SaveMulti")
        {
            permission = fw.FORM.ContainsKey("delete") ? Permissions.PERMISSION_DELETE : Att.ACCESS_ACTION_VIEW;
            foreach (string key in reqh("cb").Keys)
                model.checkAccess(model.one(key.toInt()), permission);
        }
    }

    public override void setListSearch()
    {
        list_where = " (fwentities_id IS NULL or fwentities_id=0) "; //only show uploads directly from user (not linked to specific entity)

        base.setListSearch();

        if (!Utils.isEmpty(list_filter["att_categories_id"]))
        {
            list_where += " and att_categories_id=@att_categories_id";
            list_where_params["@att_categories_id"] = list_filter["att_categories_id"].toInt();
        }
    }

    public override void getListRows()
    {
        base.getListRows();
        foreach (FwDict row in this.list_rows)
        {
            if (row["is_image"].toInt() == 1)
            {
                row["url_s"] = model.getUrl(row["id"].toInt(), "s");
            }

            var att_categories_id = row["att_categories_id"].toInt();
            if (att_categories_id > 0)
                row["cat"] = fw.model<AttCategories>().one(att_categories_id);
        }
    }

    public override FwDict IndexAction()
    {
        var ps = base.IndexAction() ?? [];

        ps["select_att_categories_ids"] = fw.model<AttCategories>().listSelectOptions();
        return ps;
    }

    public override FwDict ShowFormAction(int id = 0)
    {
        var ps = base.ShowFormAction(id) ?? [];
        var item = ps["i"] as FwDict ?? [];

        ps["url"] = model.getUrl(id);
        if (item["is_image"].toInt() == 1)
            ps["url_m"] = model.getUrl(id, "m");

        ps["select_options_att_categories_id"] = fw.model<AttCategories>().listSelectOptions(
            selected_id: id > 0 ? item["att_categories_id"] : null);

        return ps;
    }

    public override FwDict? SaveAction(int id = 0)
    {
        checkReadOnly();
        route_onerror = FW.ACTION_SHOW_FORM; //set route to go if error happens

        FwDict ps = [];
        FwDict item = reqh("item");
        var is_new = (id == 0);
        var location = "";

        Validate(id, item);
        // load old record if necessary
        // var itemOld = model.one(id);

        // set att_categories_id from category icode if provided
        if (Utils.isEmpty(item["att_categories_id"]) && !Utils.isEmpty(item["att_category"]))
        {
            var att_cat = fw.model<AttCategories>().oneByIcode(item["att_category"].toStr());
            var att_categories_id = att_cat.Count > 0 ? att_cat["id"].toInt() : 0;
            item["att_categories_id"] = att_categories_id;
        }

        // set fwentities_id from fwentity if provided
        if (Utils.isEmpty(item["fwentities_id"]) && !Utils.isEmpty(item["fwentity"]))
        {
            var ent = fw.model<FwEntities>().oneByIcode(item["fwentity"].toStr());
            var fwentities_id = ent.Count > 0 ? ent["id"].toInt() : 0;
            item["fwentities_id"] = fwentities_id;
        }

        FwDict itemdb = FormUtils.filter(item, save_fields);
        if (Utils.isEmpty(itemdb["iname"]))
            itemdb["iname"] = "new file upload";
        model.convertUserInput(itemdb);
        // Authorize the proposed parent after aliases and input types have been resolved.
        var proposed = new FwDict(model.one(id));
        Utils.mergeHash(proposed, itemdb);
        model.checkAccess(proposed, Permissions.PERMISSION_EDIT);

        if (id > 0)
        {
            model.update(id, itemdb);
            fw.flash("updated", 1);

            // Proceed upload, if any - for edit - just one file.
            if (hasPostedFile())
                model.uploadOne(id, 0, false);
        }
        else
        {
            // Proceed upload - for add - could be multiple files
            var addedAtt = model.uploadMulti(itemdb);
            if (addedAtt.Count > 0)
                id = (addedAtt[0] as FwDict)!["id"].toInt();
            fw.flash("added", 1);
            location = base_url;
        }

        // if select in popup - return json
        ps["id"] = id;
        if (id > 0)
        {
            var item_new = model.one(id);
            ps["success"] = true;
            ps["icode"] = item_new["icode"];
            ps["url"] = model.getUrl(id);
            ps["url_preview"] = model.getUrlPreview(id);
            ps["iname"] = item_new["iname"];
            ps["is_image"] = item_new["is_image"];
            ps["fsize"] = item_new["fsize"];
            ps["ext"] = item_new["ext"];
        }
        else
            ps["success"] = false;

        fw.flash("success", "File uploaded");

        return this.afterSave(true, id, is_new, FW.ACTION_SHOW_FORM, location, ps);
    }

    public override void Validate(int id, FwDict item)
    {
        // only require file during first upload
        // only require iname during update
        FwDict itemdb;
        if (id > 0)
        {
            itemdb = model.one(id);
            validateRequired(id, item, Utils.qw(required_fields));
        }
        else
        {
            itemdb = [];
            itemdb["fsize"] = "0";
        }

        if (itemdb["fsize"].toInt() == 0)
        {
            if (!hasPostedFile())
                addFormError("file1", "NOFILE");
        }

        this.validateCheckResult();
    }

    public FwDict SelectAction()
    {
        FwDict ps = [];
        string category_icode = reqs("category");
        int att_categories_id = reqi("att_categories_id");

        FwDict @params = [];
        @params["@status"] = FwModel.STATUS_ACTIVE;
        var where = $@" where a.status=@status
                          and (a.fwentities_id is null or a.fwentities_id=0)";
        if (category_icode.Length > 0)
        {
            var att_cat = fw.model<AttCategories>().oneByIcode(category_icode);
            if (att_cat.Count > 0)
            {
                att_categories_id = att_cat["id"].toInt();
            }
        }
        if (att_categories_id > 0)
        {
            where += " and a.att_categories_id=@att_categories_id";
            @params["@att_categories_id"] = att_categories_id;
        }

        var is_json = fw.isJsonExpected();
        FwList rows = db.arrayp($@"select a.*
                                     from {db.qid(model.table_name)} a
                                     {where}
                                    order by a.add_time desc", @params);
        foreach (FwDict row in rows)
        {
            row["url"] = model.getUrl(row);
            if (is_json)
                model.filterForJson(row);
        }
        ps["att_dr"] = rows;
        ps["select_att_categories_id"] = fw.model<AttCategories>().listSelectOptions();
        ps["att_categories_id"] = att_categories_id;
        ps["XSS"] = fw.Session("XSS");
        ps["_json"] = true; // enable json for Vue

        return ps;
    }
}
