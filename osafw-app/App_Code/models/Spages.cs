// Static Pages model class
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2021 Oleg Savchuk www.osalabs.com

using System;
using System.Text;
using System.Text.RegularExpressions;

namespace osafw;

public class Spages : FwModel<Spages.Row>
{
    public class Row
    {
        public int id { get; set; }
        public int parent_id { get; set; }
        public string url { get; set; } = string.Empty;
        public string iname { get; set; } = string.Empty;
        public string idesc { get; set; } = string.Empty;
        public int? head_att_id { get; set; }
        public string idesc_left { get; set; } = string.Empty;
        public string idesc_right { get; set; } = string.Empty;
        public string meta_keywords { get; set; } = string.Empty;
        public string meta_description { get; set; } = string.Empty;
        public DateTime? pub_time { get; set; }
        public string template { get; set; } = string.Empty;
        public int prio { get; set; }
        public int is_home { get; set; }
        public string redirect_url { get; set; } = string.Empty;
        public string custom_head { get; set; } = string.Empty;
        public string custom_css { get; set; } = string.Empty;
        public string custom_js { get; set; } = string.Empty;
        public int status { get; set; }
        public DateTime add_time { get; set; }
        public int add_users_id { get; set; }
        public DateTime? upd_time { get; set; }
        public int upd_users_id { get; set; }
    }

    public Spages() : base()
    {
        table_name = "spages";
    }

    // delete record, but don't allow to delete home page
    public override void delete(int id, bool is_perm = false)
    {
        var item_old = one(id);
        // home page cannot be deleted
        if (!item_old["is_home"].toBool())
        {
            try
            {
                fw.model<RagSources>().deleteByEntity(FwEntities.ICODE_SPAGE, id);
            }
            catch
            {
                // RAG tables are optional and may not be installed.
            }
            base.delete(id, is_perm);
        }
    }

    // For titles unique among siblings, pass the effective parent and exclude the current page.
    // public bool isTitleTaken(string title, int parentId, int id)
    // {
    //     return isExistsByFields(DB.h("parent_id", parentId, "iname", title), id);
    // }

    public bool isExistsByUrl(string url, int parent_id, int not_id)
    {
        FwDict where = [];
        where["parent_id"] = parent_id;
        where["url"] = url;
        where["id"] = db.opNOT(not_id);

        int val = db.value(table_name, where, "id").toInt();
        if (val > 0)
            return true;
        else
            return false;
    }

    // retun one latest record by url (i.e. with most recent pub_time if there are more than one page with such url)
    public FwDict oneByUrl(string url, int parent_id)
    {
        FwDict where = new()
        {
            ["parent_id"] = parent_id,
            ["url"] = url
        };
        return db.row(table_name, where, "pub_time desc");
    }

    // return one latest record by full_url (i.e. relative url from root, without domain)
    public FwDict oneByFullUrl(string full_url)
    {
        string[] url_parts = full_url.Split("/");
        int parent_id = 0;
        var breadcrumbs = new FwList();
        var item_full_url = "";


        FwDict item = [];
        for (int i = 1; i <= url_parts.GetUpperBound(0); i++)
        {
            item = oneByUrl(url_parts[i], parent_id);
            if (item.Count == 0)
                return item;
            parent_id = item["id"].toInt();

            item_full_url += "/" + item["url"];
            breadcrumbs.Add(new FwDict {
                { "iname", item["iname"] },
                { "url", item_full_url }
            });
        }
        // item now contains page data for the url
        if (item.Count > 0)
        {
            if (!Utils.isEmpty(item["head_att_id"]))
                item["head_att_id_url"] = fw.model<Att>().getUrl(item["head_att_id"].toInt());
        }

        // page[top_page] can be used in templates navigation
        if (breadcrumbs.Count >= 1)
            item["top_page"] = breadcrumbs[0];

        item["full_url"] = item_full_url;
        item["breadcrumbs"] = breadcrumbs;

        // columns
        if (!Utils.isEmpty(item["idesc_left"]))
        {
            if (!Utils.isEmpty(item["idesc_right"]))
                item["is_col3"] = true;
            else
                item["is_col2_left"] = true;
        }
        else if (!Utils.isEmpty(item["idesc_right"]))
            item["is_col2_right"] = true;
        else
            item["is_col1"] = true;

        return item;
    }

    public FwList listChildren(int parent_id)
    {
        var where = new FwDict {
            { "status", db.opNOT(FwModel.STATUS_DELETED)},
            { "parent_id", parent_id}
        };
        return db.array(table_name, where, "iname");
    }

    /// <summary>
    /// Reads rows from a trusted SQL predicate and returns a ParsePage tree with <c>children</c> rows.
    /// </summary>
    /// <param name="where">Trusted SQL predicate body.</param>
    /// <param name="orderby">Trusted SQL ORDER BY body.</param>
    /// <returns>ParsePage list with hierarchy stored in each row's <c>children</c> key.</returns>
    public FwList tree(string where, FwDict list_where_params, string orderby)
    {
        FwList rows = db.arrayp("select * from " + db.qid(table_name) +
                                   " where " + where +
                                   " order by " + orderby, list_where_params);
        FwList pages_tree = getPagesTree(rows, 0);
        return pages_tree;
    }

    // return parsepage array list of rows with hierarcy (children rows added to parents as "children" key)
    // RECURSIVE!
    public FwList getPagesTree(FwList rows, int parent_id, int level = 0, string parent_url = "")
    {
        FwList result = [];
        if (level > 20) // prevent infinite loop (max 20 levels)
            return result;

        foreach (FwDict row in rows)
        {
            if (parent_id == row["parent_id"].toInt())
            {
                FwDict row2 = new(row);
                row2["_level"] = level;
                // row2["_level1"] level + 1 'to easier use in templates
                var full_url = parent_url + "/" + row["url"];
                row2["full_url"] = full_url;
                row2["children"] = getPagesTree(rows, row["id"].toInt(), level + 1, full_url);
                result.Add(row2);
            }
        }

        return result;
    }

    /// <summary>
    /// Flattens a page tree for ParsePage and adds <c>leveler</c> rows for indentation.
    /// </summary>
    /// <param name="pages_tree">Tree returned by <see cref="getPagesTree"/>.</param>
    /// <returns>ParsePage list with <c>leveler</c> arrays added for nested rows.</returns>
    public FwList getPagesTreeList(FwList? pages_tree, int level = 0)
    {
        FwList result = [];

        if (pages_tree != null)
        {
            foreach (FwDict row in pages_tree)
            {
                result.Add(row);
                // add leveler
                if (level > 0)
                {
                    FwList leveler = [];
                    for (int i = 1; i <= level; i++)
                        leveler.Add(new FwDict());
                    row["leveler"] = leveler;
                }
                // subpages
                result.AddRange(getPagesTreeList((FwList?)row["children"], level + 1));
            }
        }

        return result;
    }

    /// <summary>
    /// Renders nested page options with indentation for a select element.
    /// </summary>
    /// <param name="pages_tree">Tree returned by <see cref="getPagesTree"/>.</param>
    /// <returns>HTML <c>option</c> elements.</returns>
    public string getPagesTreeSelectHtml(string selected_id, FwList? pages_tree, int level = 0)
    {
        StringBuilder result = new();
        if (pages_tree != null)
        {
            foreach (FwDict row in pages_tree)
            {
                result.AppendLine("<option value=\"" + row["id"] + "\"" + (row["id"].toStr() == selected_id ? " selected=\"selected\" " : "") + ">" + Utils.strRepeat("&#8212; ", level) + row["iname"] + "</option>");
                // subpages
                result.Append(getPagesTreeSelectHtml(selected_id, (FwList?)row["children"], level + 1));
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Builds the app-relative URL path for a page by walking its parent chain.
    /// </summary>
    /// <returns>URL like <c>/page/subpage/subsubpage</c>, or empty string when the chain is invalid.</returns>
    public string getFullUrl(int id, int level = 0)
    {
        if (id == 0 || level > 20) // prevent infinite loop
            return "";

        var item = one(id);
        // protect from infinite loop - if parent_id = id (data error)
        var parent_id = item["parent_id"].toInt();
        if (parent_id == id)
            return "/" + item["url"];
        return getFullUrl(parent_id, level + 1) + "/" + item["url"];
    }

    /// <summary>
    /// Lists parent pages from topmost ancestor to immediate parent.
    /// </summary>
    public DBList listParents(int id)
    {
        DBList result = [];
        var item = one(id);
        while (item.Count > 0)
        {
            var item_id = item["id"].toInt();
            if (item_id != id)
                result.Insert(0, item);

            item = one(item["parent_id"]);
        }
        return result;
    }

    public bool isPublished(FwDict item)
    {
        return item["status"].toInt() == FwModel.STATUS_ACTIVE && (item["pub_time"] == null || item["pub_time"].toDate() <= DateTime.UtcNow);
    }

    // render page by full url
    public void showPageByFullUrl(string full_url)
    {
        FwDict ps = [];

        // for navigation
        var pages_tree = tree("status=0", [], "parent_id, prio, iname"); // published only
        ps["pages"] = getPagesTreeList(pages_tree, 0);
        FwDict item = oneByFullUrl(full_url);

        bool is_pub;
        if (item.Count == 0 || !(is_pub = isPublished(item)) && !fw.model<Users>().isAccessLevel(Users.ACL_ADMIN))
        {
            ps["hide_std_sidebar"] = true;
            fw.parser("/error/404", ps);
            return;
        }

        var redirect_url = item["redirect_url"].toStr();
        if (!Utils.isEmpty(redirect_url))
        {
            // comment check for APP URL if you want to allow redirecting to any URL, but be careful with open redirect security issue
            if (Utils.isAppUrl(redirect_url, fw.config("ROOT_DOMAIN").toStr()))
                fw.redirect(redirect_url);
            else
                fw.logger(LogLevel.WARN, "Ignoring unsafe static page redirect_url: ", redirect_url);
        }

        var item_id = item["id"].toInt();

        // subpages navigation
        FwList subpages = listChildrenPublished(item_id);
        ps["subpages"] = subpages;
        foreach (FwDict subpage in subpages)
        {
            subpage["full_url"] = item["full_url"] + "/" + subpage["url"];
        }

        ps["page"] = item;
        ps["meta_keywords"] = item["meta_keywords"];
        ps["meta_description"] = item["meta_description"];
        ps["is_page_published"] = is_pub;
        ps["is_can_edit"] = fw.model<Users>().isAccessLevel(Users.ACL_MANAGER);
        ps["hide_std_sidebar"] = true; // TODO - control via item[template]
        fw.parser("/home/spage", ps);
    }

    public DBList listChildrenPublished(int parent_id)
    {
        var now = DateTime.UtcNow;
        return db.arrayp(@$"select *
              from {db.qid(table_name)}
             where status=0
               and (pub_time IS NULL OR pub_time<=@now)
               and parent_id=@parent_id
          order by prio desc, iname", DB.h("parent_id", parent_id, "@now", now));
    }

    // return correct url - TODO
    public string getUrl(int id, string icode, string url = "")
    {
        if (!string.IsNullOrEmpty(url))
        {
            if (Regex.IsMatch(url, "^/"))
                url = fw.config("ROOT_URL") + url;
            return url;
        }
        else
        {
            icode = str2icode(icode);
            if (!string.IsNullOrEmpty(icode))
                return fw.config("ROOT_URL") + "/Pages/" + icode;
            else
                return fw.config("ROOT_URL") + "/Pages/" + id;
        }
    }

    // TODO
    public static string str2icode(string str)
    {
        str = str.Trim();
        str = Regex.Replace(str, @"[^\w ]", " ");
        str = Regex.Replace(str, " +", "-");
        return str;
    }
}
