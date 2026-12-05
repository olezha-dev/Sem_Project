using System.Net;
using System.Text;
using project;
using Project.ORM;
using project.Server;

class program
{
    private static readonly string PagesRoot = Path.Combine(AppContext.BaseDirectory, "pages");

    static async Task Main(string[] args)
    {
        string? connectionString = Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING");
        await using var orm = string.IsNullOrWhiteSpace(connectionString) ? null : new ORM(connectionString);
        if (orm is not null)
        {
            await orm.InitializeAsync();
        }

        var router = new Router(context => ProcessRequestAsync(context, null));
        RegisterPage(router, "/", "index.html");
        RegisterPage(router, "/about", "about.html");
        RegisterPage(router, "/admin", "admin.html");
        new Handler(orm, PagesRoot).Register(router);

        string staticFolder = Path.Combine(PagesRoot, "static");
        if (Directory.Exists(staticFolder))
        {
            foreach (string filePath in Directory.EnumerateFiles(staticFolder))
            {
                RegisterFile(router, "/static/" + Uri.EscapeDataString(Path.GetFileName(filePath)), filePath);
            }
        }

        using var listener = new HttpListener();
        int port = int.TryParse(Environment.GetEnvironmentVariable("DURAK_PORT"), out int configuredPort)
            && configuredPort is > 0 and <= 65535 ? configuredPort : 8080;
        string address = $"http://localhost:{port}/";
        listener.Prefixes.Add(address);
        listener.Start();
        Console.WriteLine($"Сервер запущен на {address}. Страницы: {PagesRoot}");

        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                Console.Error.WriteLine($"Ошибка при получении запроса: {ex.Message}");
                continue;
            }

            await router.HandleAsync(context);
        }
    }

    private static void RegisterPage(Router router, string route, string fileName)
    {
        string filePath = Path.Combine(PagesRoot, fileName);
        RegisterFile(router, route, filePath);
        RegisterFile(router, "/" + fileName, filePath);
    }

    private static void RegisterFile(Router router, string route, string filePath) =>
        router.Register("GET", route, context => ProcessRequestAsync(context, filePath));

    private static async Task ProcessRequestAsync(HttpListenerContext context, string? filePath)
    {
        string path = context.Request.Url?.AbsolutePath ?? "/";
        HttpStatusCode statusCode;
        string contentType;
        byte[] buffer;

        try
        {
            if (filePath is null)
            {
                throw new FileNotFoundException();
            }

            buffer = await File.ReadAllBytesAsync(filePath);
            statusCode = HttpStatusCode.OK;
            contentType = ContentTypes.Types.GetValueOrDefault(
                Path.GetExtension(filePath), "application/octet-stream");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            statusCode = HttpStatusCode.NotFound;
            contentType = "text/html; charset=utf-8";
            buffer = BuildErrorPage("Страница не найдена");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Ошибка обработки запроса {path}: {ex}");
            statusCode = HttpStatusCode.InternalServerError;
            contentType = "text/html; charset=utf-8";
            buffer = BuildErrorPage("Внутренняя ошибка сервера");
        }

        HttpListenerResponse response = context.Response;
        try
        {
            response.StatusCode = (int)statusCode;
            response.ContentType = contentType;
            response.Headers[HttpResponseHeader.CacheControl] = "no-cache";
            response.ContentLength64 = buffer.Length;
            if (context.Request.HttpMethod != "HEAD")
            {
                await response.OutputStream.WriteAsync(buffer);
            }

            response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException)
        {
            Console.Error.WriteLine($"Ошибка отправки ответа для {path}: {ex.Message}");
            response.Abort();
        }
    }

    private static byte[] BuildErrorPage(string heading) =>
        Encoding.UTF8.GetBytes(
            $"<!doctype html><html lang=\"ru\"><meta charset=\"utf-8\"><title>{heading}</title>" +
            $"<h1>{heading}</h1><p><a href=\"/\">На главную</a></p></html>");
}
