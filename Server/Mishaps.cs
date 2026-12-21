namespace WhileYouWereOut.Server;

/// <summary>
/// What a player gets when something in the server breaks: that it did, and nothing about what. The window and the crash
/// reports get the rest, from ASP.NET's own line about it.
/// </summary>
public static class Mishaps
{
    public const string Broke = "Something broke on the server. It's been written down. Try again in a minute.";

    public static ExceptionHandlerOptions Handler => new()
    {
        // A request that made no sense is the sender's trouble, and says so itself.
        StatusCodeSelector = e => e is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
        ExceptionHandler = context => SafeHeaders(context, () =>
        {
            context.Response.ContentType = "text/plain; charset=utf-8";
            return context.Response.WriteAsync(context.Response.StatusCode < 500 ? "The server couldn't make sense of that." : Broke);
        }),
    };

    /// <summary>On every reply, the ones about something breaking included.</summary>
    public static Task SafeHeaders(HttpContext context, Func<Task> next)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        return next();
    }
}
