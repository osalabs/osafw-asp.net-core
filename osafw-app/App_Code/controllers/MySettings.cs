// My Settings controller
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2021 Oleg Savchuk www.osalabs.com

namespace osafw;

public class MySettingsController : FwController
{
    public static new int access_level = Users.ACL_MEMBER;

    protected Users model = new();

    public override void init(FW fw)
    {
        base.init(fw);
        model.init(fw);
        required_fields = "email"; // default required fields, space-separated
        base_url = "/My/Settings"; // base url for the controller

        save_fields = "email fname lname address1 address2 city state zip phone lang ui_theme ui_mode date_format time_format timezone";

        is_readonly = false;//allow update my stuff
    }

    public void IndexAction()
    {
        fw.redirect(base_url + "/new");
    }

    public FwDict ShowFormAction()
    {
        FwDict ps = [];
        FwDict item = reqh("item");
        var id = fw.userId;

        if (isGet())
            item = model.one(id);
        else
        {
            // read from db
            FwDict itemdb = model.one(id);
            // and merge new values from the form
            Utils.mergeHash(itemdb, item);
            item = itemdb;
        }

        ps["id"] = id;
        ps["i"] = item;

        return ps;
    }

    public void SaveAction()
    {
        route_onerror = FW.ACTION_SHOW_FORM; //set route to go if error happens

        var item = reqh("item");
        var id = fw.userId;
        var selectedTimezone = item["timezone"].toStr().Trim();
        var detectedTimezone = item["timezone_auto"].toStr().Trim();
        item["timezone"] = selectedTimezone;
        // Empty timezone means "auto"; use the browser-detected zone for the active session only.
        var effectiveTimezone = !string.IsNullOrEmpty(selectedTimezone)
            ? selectedTimezone
            : !string.IsNullOrEmpty(detectedTimezone) ? detectedTimezone : fw.userTimezone;
        var isDateTimePrefsChanged =
            item["date_format"].toInt(fw.userDateFormat) != fw.userDateFormat
            || item["time_format"].toInt(fw.userTimeFormat) != fw.userTimeFormat
            || effectiveTimezone != fw.userTimezone;

        Validate(id, item);
        // load old record if necessary
        // var itemOld = model.one(id);

        FwDict itemdb = FormUtils.filter(item, save_fields);

        model.update(id, itemdb);

        model.reloadSession(is_clear: isDateTimePrefsChanged);
        if (string.IsNullOrEmpty(selectedTimezone))
            fw.Session("timezone", effectiveTimezone);
        fw.flash("record_updated", 1);

        afterSave(true, id);
    }

    public void Validate(int id, FwDict item)
    {
        bool result = true;
        result &= validateRequired(id, item, Utils.qw(required_fields));
        if (result && model.isExists(item["email"].toStr(), id))
        {
            result = false;
            addFormError("email", "EXISTS");
        }
        if (result && !FormUtils.isEmail(item["email"].toStr()))
        {
            result = false;
            addFormError("email", "EMAIL");
        }

        // Optional North American phone format. Leave the field empty to clear it.
        // string phone = item["phone"].toStr().Trim();
        // if (result && phone.Length > 0 && !FormUtils.isPhone(phone))
        //     addFormError("phone", "INVALID");

        this.validateCheckResult();
    }
}
