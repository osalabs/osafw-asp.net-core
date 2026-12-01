using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Extensions.Primitives;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace osafw.Tests;

[TestClass]
public class AppFeedbackControllerTests
{
    private sealed class TestUsers : Users
    {
        public override bool isReadOnly(int id = -1) => false;
        public override FwDict getRBAC(int? users_id = null, string? resource_icode = null) => [];
    }

    [TestMethod]
    [DataRow(false, true, "POST", "token", null)]
    [DataRow(true, false, "POST", "token", null)]
    [DataRow(true, true, "GET", null, null)]
    [DataRow(true, true, "POST", "wrong-token", null)]
    [DataRow(true, true, "POST", null, "?XSS=token")]
    public void SubmitRoute_RejectsDisabledAnonymousNonPostAndMissingBodyToken(
        bool isEnabled, bool isMember, string method, string? bodyToken, string? query)
    {
        using var response = new MemoryStream();
        var context = request(response, isMember, method, bodyToken, query);
        using var scope = new FwTestScope(name => new RejectingDb(name), settings(isEnabled), context);
        var fw = scope.Fw;
        TestHelpers.RegisterModel<Users>(fw, new TestUsers());
        fw.setRoute(fw.getRoute());
        Assert.AreEqual("AppFeedback", fw.route.controller);

        try
        {
            fw.callRoute();
        }
        catch (AuthException)
        {
            return;
        }

        Assert.AreEqual(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [TestMethod]
    public void SubmitRoute_RejectsAliasOutsideFeedbackTransportLimit()
    {
        using var response = new MemoryStream();
        var context = request(response, isMember: true, method: "POST", bodyToken: "token");
        context.Request.Path = "/AppFeedback!/(Submit)";
        using var scope = new FwTestScope(name => new RejectingDb(name), settings(isEnabled: true), context);
        var fw = scope.Fw;
        TestHelpers.RegisterModel<Users>(fw, new TestUsers());
        fw.setRoute(fw.getRoute());
        Assert.AreEqual("AppFeedback", fw.route.controller);
        Assert.ThrowsExactly<AuthException>(fw.callRoute);
    }

    [TestMethod]
    public void SubmitRoute_ReportsUnconfiguredDeliveryToAuthorizedMember()
    {
        using var response = new MemoryStream();
        var context = request(response, isMember: true, method: "POST", bodyToken: "token");
        using var scope = new FwTestScope(name => new RejectingDb(name), settings(isEnabled: true), context);
        var fw = scope.Fw;
        TestHelpers.RegisterModel<Users>(fw, new TestUsers());
        fw.setRoute(fw.getRoute());
        fw.callRoute();

        Assert.AreEqual(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.AreEqual("no-store", context.Response.Headers.CacheControl.ToString());
        StringAssert.Contains(Encoding.UTF8.GetString(response.ToArray()), "Feedback delivery is not configured");
    }

    private static Dictionary<string, string?> settings(bool isEnabled) => new()
    {
        ["appSettings:APP_FEEDBACK_ENABLED"] = isEnabled ? "true" : "false",
        ["appSettings:APP_FEEDBACK_URL"] = "",
        ["appSettings:template"] = TestHelpers.TemplateRoot(),
    };

    private static HttpContext request(MemoryStream response, bool isMember, string method, string? bodyToken, string? query = null)
    {
        var context = TestHelpers.CreateHttpContext("localhost");
        if (isMember)
        {
            context.Session.SetString("user_id", "153");
            context.Session.SetString("access_level", Users.ACL_MEMBER.ToString());
        }

        context.Session.SetString("XSS", "token");
        context.Request.Method = method;
        context.Request.Path = "/AppFeedback/(Submit)";
        context.Request.QueryString = new QueryString(query);
        context.Request.Headers.Accept = "application/json";
        context.Response.Body = response;

        if (method == "POST")
        {
            var bodyValues = new Dictionary<string, StringValues>();
            if (bodyToken != null)
                bodyValues["XSS"] = bodyToken;
            byte[] details = Encoding.UTF8.GetBytes("""
                {"submission_id":"a8533cc0-0cca-47de-a63b-88cc51e23d70","conversation":[{"role":"user","text":"Add a field"}]}
                """);
            context.Request.ContentType = "multipart/form-data";
            context.Request.Form = new FormCollection(bodyValues, new FormFileCollection
            {
                new FormFile(new MemoryStream(details), 0, details.Length, "details", "details"),
            });
        }

        return context;
    }
}
