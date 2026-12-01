using Microsoft.AspNetCore.Http;
using System;
using System.Threading;
using System.Threading.RateLimiting;

namespace osafw;

/// <summary>Accepts feedback from authenticated members when the site enables the composer.</summary>
public class AppFeedbackController : FwController
{
    internal const string ROUTE_PREFIX = "/AppFeedback";
    internal const long MAX_REQUEST_BYTES = 9 * 1024 * 1024;

    public static new int access_level = Users.ACL_MEMBER;

    private static readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(
        key => RateLimitPartition.GetTokenBucketLimiter(key, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = 12,
            TokensPerPeriod = 12,
            ReplenishmentPeriod = TimeSpan.FromMinutes(1),
            AutoReplenishment = true,
        }));

    public override void checkAccess()
    {
        if (!fw.request.Path.StartsWithSegments(ROUTE_PREFIX, StringComparison.OrdinalIgnoreCase) ||
            !fw.isLogged || fw.userAccessLevel < access_level || !fw.config("APP_FEEDBACK_ENABLED").toBool())
            throw new AuthException("Feedback is not available.");
    }

    public FwDict TranscribeAction() => run((service, form, cancellation) =>
        new FwDict { ["text"] = service.transcribeAsync(form.Files.GetFile("audio"), cancellation).GetAwaiter().GetResult() });

    public FwDict DiscussAction() => run((service, form, cancellation) =>
        new FwDict { ["question"] = service.discussAsync(form.Files.GetFile("details"), cancellation).GetAwaiter().GetResult() });

    public FwDict PrepareAction() => run((service, form, cancellation) =>
    {
        var brief = service.prepareAsync(form.Files.GetFile("details"), cancellation).GetAwaiter().GetResult();
        return new FwDict
        {
            ["title"] = brief?.Title,
            ["description"] = brief?.Description,
        };
    });

    public FwDict SubmitAction() => run((service, form, cancellation) =>
    {
        service.submitAsync(form.Files.GetFile("details"), form.Files.GetFile("screenshot"), cancellation).GetAwaiter().GetResult();
        return new FwDict { ["success"] = true };
    });

    private FwDict run(Func<AppFeedbackService, IFormCollection, CancellationToken, FwDict> action)
    {
        enforcePost();

        // Require the token in the body even when FW has merged form and query inputs.
        if (!fw.request.HasFormContentType || string.IsNullOrEmpty(fw.Session("XSS")) ||
            fw.request.Form["XSS"].ToString() != fw.Session("XSS"))
            throw new AuthException();

        using var lease = limiter.AttemptAcquire(fw.request.Host.Host.ToUpperInvariant() + ":" + fw.userId);
        if (!lease.IsAcquired)
            return result(StatusCodes.Status429TooManyRequests, "Too many feedback requests. Wait a minute and try again.");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(fw.context.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            var payload = action(new AppFeedbackService(fw), fw.request.Form, deadline.Token);
            fw.cache_control = "no-store";
            return new FwDict { ["_json"] = payload };
        }
        catch (UserException ex)
        {
            return result(StatusCodes.Status400BadRequest, ex.Message);
        }
        catch (AppFeedbackService.UnavailableException ex)
        {
            return result(StatusCodes.Status503ServiceUnavailable, ex.Message);
        }
        catch (Exception ex)
        {
            // Provider exceptions can contain excerpts from requests or responses.
            logger(LogLevel.WARN, "Feedback request failed:", fw.route.action, ex.GetType().Name);
            return result(StatusCodes.Status502BadGateway, fw.route.action == "Submit"
                ? "Could not confirm delivery. Your draft is still here. You can retry."
                : "The feedback AI service is unavailable. You can continue by typing.");
        }
    }

    private FwDict result(int status, string message)
    {
        fw.context.Response.StatusCode = status;
        fw.cache_control = "no-store";
        return new FwDict { ["_json"] = new FwDict { ["message"] = message } };
    }
}
