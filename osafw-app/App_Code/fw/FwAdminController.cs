// Base Admin screens controller
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2021 Oleg Savchuk www.osalabs.com

using System;

namespace osafw;

public class FwAdminController : FwController
{
    public static new int access_level = Users.ACL_SITEADMIN;
    //public static new string route_default_action = FW.ACTION_INDEX; //empty|Index|Show - calls IndexAction or ShowAction accordingly if no requested controller action found. If empty (default) - show template from /cur_controller/cur_action dir

    public override void init(FW fw)
    {
        base.init(fw);
    }

    public virtual FwDict? IndexAction()
    {
        // get filters from the search form
        this.initFilter();

        this.setListSorting();

        this.setListSearch();
        this.setListSearchStatus(); // status field is not always in table, so keep it separate

        // Optional f[only_id] filter. In an application override setListSearch() and call base first.
        // int filterId = list_filter["only_id"].toInt();
        // if (filterId > 0)
        // {
        //     list_where += " AND " + db.qid(model0.field_id) + " = @only_id";
        //     list_where_params["only_id"] = filterId;
        // }

        this.getListRows();

        // Use f[selected_id] to mark a row. In the row template use <~mark if="is_selected" inline>Selected</~mark>.
        // int selectedId = list_filter["selected_id"].toInt();
        // foreach (FwDict row in list_rows)
        //     row["is_selected"] = selectedId > 0 && row[model0.field_id].toInt() == selectedId;

        // set standard output parse strings
#pragma warning disable CS0618 // Preserve dispatch to existing project overrides of setPS().
        var ps = this.setPS();
#pragma warning restore CS0618

        // userlists support if necessary
        if (this.is_userlists)
            this.setUserLists(ps);

        return ps;
    }

    //Prev/Next navigation
    public virtual FwDict NextAction(string form_id)
    {
        return buildPrevNextRedirect(form_id);
    }

    public virtual FwDict? ShowAction(int id)
    {
        FwDict ps = [];
        var item = modelOneOrFail(id);

        setAddUpdUser(ps, item);

        // userlists support if necessary
        if (this.is_userlists)
            this.setUserLists(ps, id);

        ps["id"] = id;
        ps["i"] = item;
        setPSReturnContext(ps);
        ps["related_id"] = related_id;
        ps["base_url"] = base_url;
        ps["is_userlists"] = is_userlists;
        ps["is_activity_logs"] = is_activity_logs;
        ps["is_readonly"] = is_readonly;

        return ps;
    }

    /// <summary>
    /// Builds ParsePage data for adding or editing one entity row.
    /// </summary>
    /// <returns>Template data containing <c>id</c> and <c>i</c> row fields.</returns>
    public virtual FwDict? ShowFormAction(int id = 0)
    {
        FwDict ps = [];
        var item = reqh("item"); // set defaults from request params

        if (isGet())
        {
            if (id > 0)
            {
                // edit screen
                item = modelOneOrFail(id);
            }
            else
            {
                // add new screen
                FwDict item_new = [];
                Utils.mergeHash(item_new, form_new_defaults); // use hardcoded defaults if any
                Utils.mergeHash(item_new, item); // override with passed defaults
                item = item_new;
            }
        }
        else
        {
            // read from db
            FwDict itemdb = modelOne(id);
            // and merge new values from the form
            Utils.mergeHash(itemdb, item);
            item = itemdb;
        }

        setAddUpdUser(ps, item);

        ps["id"] = id;
        ps["i"] = item;
        setPSReturnContext(ps);
        ps["related_id"] = related_id;
        ps["is_readonly"] = is_readonly;
        ps["is_showform"] = true; // flag for template that we are in show form
        var formErrors = fw.getFormErrors();
        if (formErrors.Count > 0)
            logger(formErrors);

        return ps;
    }

    public virtual FwDict? SaveAction(int id = 0)
    {
        route_onerror = FW.ACTION_SHOW_FORM;
        // checkXSS() 'no need to check in standard SaveAction, but add to your custom actions that modifies data
        if (this.save_fields == null)
            throw new Exception("No fields to save defined, define in Controller.save_fields");

        checkReadOnly();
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

        id = this.modelAddOrUpdate(id, itemdb);

        if (routeRefreshSaveToShowForm(id))
            return null;

        return this.afterSave(success, id, is_new);
    }

    public virtual void Validate(int id, FwDict item)
    {
        bool result = this.validateRequired(id, item, this.required_fields);

        // Example for a controller with unique names. Exclude the current row on edits.
        // if (result && item.TryGetValue("iname", out var name) && model0.isExistsByField(name.toStr(), id, "iname"))
        //     addFormError("iname", "EXISTS");

        this.validateCheckResult();
    }

    public virtual void validate<TRow>(int id, TRow dto) where TRow : class, new()
    {
        ArgumentNullException.ThrowIfNull(dto);
        Validate(id, dto.toFwDict());
    }

    public virtual void ShowDeleteAction(int id)
    {
        checkReadOnly();

        var ps = new FwDict()
        {
            {"i", modelOneOrFail(id)},
            {"related_id", this.related_id},
            {"base_url", this.base_url},
        };
        setPSReturnContext(ps);

        fw.parser("/common/form/showdelete", ps);
    }

    public virtual FwDict? DeleteAction(int id)
    {
        enforceMethod("POST", "DELETE");
        checkReadOnly();

        modelDelete(id);
        fw.flash("onedelete", 1);
        return this.afterSave(true);
    }

    public virtual FwDict? RestoreDeletedAction(int id)
    {
        checkReadOnly();

        model0.update(id, new FwDict() { { model0.field_status, FwModel.STATUS_ACTIVE } });

        fw.flash("record_updated", 1);
        return this.afterSave(true, id);
    }

    public virtual FwDict? SaveMultiAction()
    {
        enforceMethod("POST", "PUT", "PATCH");
        route_onerror = FW.ACTION_INDEX;

        FwDict cbses = reqh("cb");
        bool is_delete = fw.FORM.ContainsKey("delete");
        if (is_delete)
            checkReadOnly();

        int user_lists_id = reqi("addtolist");
        var remove_user_lists_id = reqi("removefromlist");

        if (user_lists_id > 0)
        {
            var user_lists = fw.model<UserLists>().one(user_lists_id);
            if (user_lists.Count == 0 || user_lists["add_users_id"].toInt() != fw.userId)
                throw new UserException("Wrong Request");
        }

        int ctr = saveMultiRows(cbses.Keys, is_delete, user_lists_id, remove_user_lists_id);

        saveMultiResult(ctr, is_delete, user_lists_id, remove_user_lists_id);

        return this.afterSave(true, new FwDict() { { "ctr", ctr } });
    }

    /// <summary>
    /// Returns autocomplete quick-search items for admin lists.
    /// </summary>
    /// <returns><see cref="FwDict"/> with a JSON payload containing autocomplete strings.</returns>
    public virtual FwDict QuickSearchAction()
    {
        var q = reqs("q").Trim();
        StrList items = [];
        if (string.IsNullOrEmpty(q))
            return new FwDict { { "_json", items } };

        var rows = model0.listSelectOptionsAutocomplete(q);
        foreach (FwDict row in rows)
            items.Add(FormUtils.formatAutocomplete(row["iname"].toStr(), row["id"].toStr()));

        return new FwDict { { "_json", items } };
    }

    /// <summary>
    /// Navigates to a record by id or falls back to list filtering when quick-search input is not an id.
    /// </summary>
    /// <returns><see cref="FwDict"/> with redirect instructions for the UI.</returns>
    public virtual FwDict GoAction()
    {
        var s = reqs("s").Trim();
        if (string.IsNullOrEmpty(s))
            return new FwDict { { "_redirect", base_url } };

        var is_edit = reqb("is_edit");
        var id = FormUtils.idFromAutocomplete(s, reqb("is_quick_search_selection"));
        if (id > 0)
        {
            var item = modelOne(id);
            if (item.Count > 0)
            {
                var url = base_url + "/" + id + (is_edit ? "/edit" : "");
                if (related_id.Length > 0)
                    url = Utils.addUrlQueryParam(url, "related_id", related_id);
                url = Utils.addReturnUrlQuery(url, return_url, return_title);
                return new FwDict
                {
                    { "_redirect", url },
                    { "id", id }
                };
            }
        }

        var list_url = base_url + "/?dofilter=1&f[s]=" + Utils.urlescape(s);
        if (related_id.Length > 0)
            list_url = Utils.addUrlQueryParam(list_url, "related_id", related_id);
        list_url = Utils.addReturnUrlQuery(list_url, return_url, return_title);
        return new FwDict { { "_redirect", list_url } };
    }

}
