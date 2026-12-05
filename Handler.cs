using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using project.Server;

namespace Project.ORM;

internal sealed class Handler(ORM? orm, string pagesRoot)
{
    private const string Login = "olezha";
    private const string Email = "Oleg.Cher.Hello@yandex.ru";
    private const int PasswordIterations = 600_000;
    private static readonly byte[] PasswordSalt = Convert.FromHexString("B80DA4CDDBB3377B2D35F0F8065D01F6");
    private static readonly byte[] PasswordHash = Convert.FromHexString("BA2FCC1DBF208ABEC2B8AD8BE30CC9B2AC1F57B795FB6C6E57491EAEA19BE8B9");
    private const string SessionCookie = "durak_session";
    private const int MaxImageSize = 2 * 1024 * 1024;
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, DateTimeOffset> _sessions = new();
    private DateTimeOffset _loginWindow;
    private int _attempts;

    public void Register(Router router)
    {
        router.Register("POST", "/login", context => HandleAsync(context, LoginAsync));
        router.Register("POST", "/logout", context => HandleAsync(context, LogoutAsync));
        router.Register("GET", "/login", context => HandleAsync(context, AccountAsync));
        router.Register("GET", "/login.html", context => HandleAsync(context, AccountAsync));
        router.Register("POST", "/admin/cards", context => HandleAsync(context, CreateCardAsync));
        router.Register("GET", "/catalog", context => HandleAsync(context, CatalogAsync));
        router.Register("GET", "/catalog.html", context => HandleAsync(context, CatalogAsync));
        router.Register("GET", "/card", context => HandleAsync(context, c => CardAsync(c, false)));
        router.Register("GET", "/card.html", context => HandleAsync(context, c => CardAsync(c, false)));
        router.Register("GET", "/card/revealed", context => HandleAsync(context, c => CardAsync(c, true)));
        router.Register("GET", "/card-revealed.html", context => HandleAsync(context, c => CardAsync(c, true)));
        router.Register("GET", "/card/image", context => HandleAsync(context, ImageAsync));
    }

    private async Task LoginAsync(HttpListenerContext context)
    {
        var data = await ReadJsonAsync<LoginInput>(context.Request, 8192);
        if (data?.Login?.Trim() is not { Length: > 0 and <= 50 } login
            || data.Email?.Trim() is not { Length: > 0 and <= 254 } email
            || !MailAddress.TryCreate(email, out var address)
            || !string.Equals(email, address.Address, StringComparison.OrdinalIgnoreCase)
            || data.Password is not { Length: > 0 and <= 256 } password)
        {
            await ReplyAsync(context, 400, "Введите логин, email и пароль.");
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (now >= _loginWindow)
        {
            _loginWindow = now.AddMinutes(1);
            _attempts = 0;
        }
        if (_attempts >= 10)
        {
            context.Response.Headers["Retry-After"] = Math.Ceiling((_loginWindow - now).TotalSeconds).ToString();
            await ReplyAsync(context, 429, "Слишком много попыток. Повторите через минуту.");
            return;
        }

        var passwordMatches = CryptographicOperations.FixedTimeEquals(
            PasswordHash, Rfc2898DeriveBytes.Pbkdf2(
                password, PasswordSalt, PasswordIterations, HashAlgorithmName.SHA256, PasswordHash.Length));
        if (!passwordMatches || !string.Equals(login, Login, StringComparison.Ordinal)
            || !string.Equals(email, Email, StringComparison.OrdinalIgnoreCase))
        {
            _attempts++;
            await ReplyAsync(context, 401, "Неверный логин, email или пароль.");
            return;
        }

        foreach (var expired in _sessions.Where(session => session.Value <= now).Select(session => session.Key).ToArray())
            _sessions.Remove(expired);
        if (context.Request.Cookies[SessionCookie]?.Value is { } previous)
            _sessions.Remove(previous);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _sessions[token] = now.Add(SessionLifetime);
        var secure = context.Request.IsSecureConnection ? "; Secure" : "";
        context.Response.AppendHeader("Set-Cookie",
            $"{SessionCookie}={token}; Path=/; HttpOnly; SameSite=Strict; Max-Age=28800{secure}");
        _attempts = 0;
        await ReplyAsync(context, 200, "Вход выполнен.", "/login");
    }

    private async Task AccountAsync(HttpListenerContext context)
    {
        var html = await LoadPageAsync("login.html");
        if (HasSession(context.Request))
        {
            html = html.Replace("<h1>ВОЙТИ</h1>", "<h1>АККАУНТ</h1>");
            html = Regex.Replace(html, "<form\\b[\\s\\S]*?</form>", _ => $"""
                <form method="post" action="/logout" class="mockup-form">
                  <p>Вы вошли как <strong>{WebUtility.HtmlEncode(Login)}</strong>.</p>
                  <p><a href="/admin">Создать карточку</a></p>
                  <button class="form-submit" type="submit">ВЫЙТИ</button>
                  <p class="form-status" role="status"></p>
                </form>
                """);
        }

        await SendHtmlAsync(context, html);
    }

    private async Task LogoutAsync(HttpListenerContext context)
    {
        await ReadJsonAsync<JsonElement>(context.Request, 1024);
        if (context.Request.Cookies[SessionCookie]?.Value is { } token)
            _sessions.Remove(token);

        var secure = context.Request.IsSecureConnection ? "; Secure" : "";
        context.Response.AppendHeader("Set-Cookie",
            $"{SessionCookie}=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0{secure}");
        await ReplyAsync(context, 200, "Вы вышли из аккаунта.", "/login");
    }

    private bool HasSession(HttpListenerRequest request) =>
        request.Cookies[SessionCookie]?.Value is { } token &&
        _sessions.TryGetValue(token, out var expires) && expires > DateTimeOffset.UtcNow;

    private async Task CreateCardAsync(HttpListenerContext context)
    {
        if (orm is null)
        {
            await ReplyAsync(context, 503, "Карточка не сохранена: задайте POSTGRES_CONNECTION_STRING и перезапустите сервер.");
            return;
        }

        var data = await ReadJsonAsync<CardInput>(context.Request, 3 * 1024 * 1024);
        if (data?.Title?.Trim() is not { Length: > 0 and <= 100 } title
            || data.Description?.Trim() is not { Length: > 0 and <= 1000 } description
            || data.Suit?.Trim() is not { Length: > 0 and <= 40 } suit
            || data.Image is not { } image || !TryDecodeImage(image, out _, out _))
        {
            await ReplyAsync(context, 400, "Заполните поля и выберите изображение PNG, JPEG, GIF или WebP до 2 МБ.");
            return;
        }

        var card = await orm.InsertCardAsync(title, image, description, suit);
        await ReplyAsync(context, 201, "Карточка создана.", $"/card/revealed?id={card.Id}");
    }

    private async Task CatalogAsync(HttpListenerContext context)
    {
        var html = await LoadPageAsync("catalog.html");
        if (orm is not null)
        {
            html = RenderCatalog(html, await orm.GetCardSummariesAsync());
        }
        await SendHtmlAsync(context, html);
    }

    internal static string RenderCatalog(string html, IEnumerable<(int Id, string Title)> cards)
    {
        var entries = cards.Select(card =>
            $"""<li><a class="card-face saved-card" href="/card?id={card.Id}"><img src="/card/image?id={card.Id}" alt="{WebUtility.HtmlEncode(card.Title)}"></a></li>""");
        return html.Replace("<!-- saved-cards -->", string.Join("\n", entries));
    }

    private async Task CardAsync(HttpListenerContext context, bool revealed)
    {
        var html = await LoadPageAsync(revealed ? "card-revealed.html" : "card.html");
        if (context.Request.QueryString["id"] is not null)
        {
            var card = await FindCardAsync(context);
            if (card is null)
            {
                await SendHtmlAsync(context, """<h1>Карточка не найдена</h1><a href="/catalog">К каталогу</a>""", 404);
                return;
            }
            html = html.Replace("<!-- card-query -->", $"?id={card.Id}");
            if (revealed)
            {
                html = html.Replace("/static/Card%201.svg", $"/card/image?id={card.Id}")
                    .Replace("class=\"card-face\"", "class=\"card-face saved-card\"");
                html = Regex.Replace(html, "<!-- card-(title|description|suit) -->[^<]*", match =>
                    WebUtility.HtmlEncode(match.Groups[1].Value switch
                    {
                        "title" => card.Title,
                        "description" => card.Description,
                        _ => card.Suit
                    }));
            }
        }
        else
        {
            html = html.Replace("<!-- card-query -->", "");
        }
        await SendHtmlAsync(context, html);
    }

    private async Task ImageAsync(HttpListenerContext context)
    {
        var card = await FindCardAsync(context);
        if (card is null)
        {
            await SendAsync(context, 404, "text/plain; charset=utf-8", []);
            return;
        }
        if (!TryDecodeImage(card.ImageUrl, out var mime, out var bytes))
        {
            mime = "image/svg+xml";
            bytes = await File.ReadAllBytesAsync(Path.Combine(pagesRoot, "static", "Card 1.svg"));
        }
        await SendAsync(context, 200, mime, bytes);
    }

    private async Task<Card?> FindCardAsync(HttpListenerContext context) =>
        orm is not null && int.TryParse(context.Request.QueryString["id"], out var id) && id > 0
            ? await orm.GetCardByIdAsync(id)
            : null;

    private Task<string> LoadPageAsync(string file) => File.ReadAllTextAsync(Path.Combine(pagesRoot, file));

    private static bool TryDecodeImage(string image, out string mime, out byte[] bytes)
    {
        mime = "";
        bytes = [];
        int separator = image.IndexOf(',');
        if (separator < 0 || image.Length - separator - 1 > ((MaxImageSize + 2) / 3) * 4)
            return false;

        mime = image[..separator] switch
        {
            "data:image/png;base64" => "image/png",
            "data:image/jpeg;base64" => "image/jpeg",
            "data:image/gif;base64" => "image/gif",
            "data:image/webp;base64" => "image/webp",
            _ => ""
        };
        if (mime.Length == 0)
            return false;
        try { bytes = Convert.FromBase64String(image[(separator + 1)..]); }
        catch (FormatException) { return false; }
        if (bytes.Length > MaxImageSize)
            return false;
        var header = bytes.AsSpan();
        return mime switch
        {
            "image/png" => header.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "image/jpeg" => header.StartsWith(new byte[] { 255, 216, 255 }),
            "image/gif" => header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8),
            "image/webp" => header.Length >= 12 && header.StartsWith("RIFF"u8) && header[8..].StartsWith("WEBP"u8),
            _ => false
        };
    }

    private static async Task<T?> ReadJsonAsync<T>(HttpListenerRequest request, int limit)
    {
        if (!string.Equals(request.ContentType?.Split(';')[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase))
            throw new RequestError(415, "Ожидается запрос application/json.");
        if (request.ContentLength64 > limit)
            throw new RequestError(413, "Слишком большой запрос.");

        using var body = new MemoryStream();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var buffer = new byte[8192];
        int read;
        while ((read = await request.InputStream.ReadAsync(buffer, timeout.Token)) > 0)
        {
            if (body.Length + read > limit)
                throw new RequestError(413, "Слишком большой запрос.");
            body.Write(buffer, 0, read);
        }
        return JsonSerializer.Deserialize<T>(body.GetBuffer().AsSpan(0, (int)body.Length), JsonOptions);
    }

    private static async Task HandleAsync(HttpListenerContext context, Func<HttpListenerContext, Task> handler)
    {
        try { await handler(context); }
        catch (RequestError ex) { await ReplyAsync(context, ex.Status, ex.Message); }
        catch (JsonException) { await ReplyAsync(context, 400, "Некорректный запрос."); }
        catch (OperationCanceledException) { await ReplyAsync(context, 408, "Время ожидания запроса истекло."); }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            if (context.Request.HttpMethod == "POST")
                await ReplyAsync(context, 500, "Внутренняя ошибка сервера.");
            else
                await SendHtmlAsync(context, """<h1>Внутренняя ошибка сервера</h1><a href="/">На главную</a>""", 500);
        }
    }

    private static Task ReplyAsync(HttpListenerContext context, int status, string message, string? redirect = null) =>
        SendAsync(context, status, "application/json; charset=utf-8",
            JsonSerializer.SerializeToUtf8Bytes(new { message, redirect }));

    private static Task SendHtmlAsync(HttpListenerContext context, string html, int status = 200) =>
        SendAsync(context, status, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));

    private static async Task SendAsync(HttpListenerContext context, int status, string type, byte[] body)
    {
        var response = context.Response;
        try
        {
            response.StatusCode = status;
            response.ContentType = type;
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.ContentLength64 = body.Length;
            if (context.Request.HttpMethod != "HEAD")
                await response.OutputStream.WriteAsync(body);
            response.Close();
        }
        catch (Exception ex) when (ex is IOException or HttpListenerException or ObjectDisposedException)
        {
            response.Abort();
        }
    }

    private sealed record LoginInput(string? Login, string? Email, string? Password);
    private sealed record CardInput(string? Title, string? Description, string? Suit, string? Image);
    private sealed class RequestError(int status, string message) : Exception(message)
    {
        public int Status { get; } = status;
    }
}
