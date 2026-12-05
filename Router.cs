
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;

namespace project.Server
{
    public class Router
    {
        private readonly Dictionary<(string Method, string Path),Func<HttpListenerContext, Task> > _routes = new();
        private readonly Func<HttpListenerContext, Task>? _fallback;

        public Router(Func<HttpListenerContext, Task>? fallback = null)
        {
            _fallback = fallback;
        }

        public void Register(
            string method,
            string path,
            Func<HttpListenerContext, Task> handler)
        {
            _routes[(method.ToUpperInvariant(), NormalizePath(path))] = handler;
        }

        public async Task HandleAsync( HttpListenerContext context)
        {
            var handler = Resolve(context.Request.HttpMethod, context.Request.Url?.AbsolutePath ?? "/");
            if (handler is not null)
            {
                await handler(context);
                return;
            }

            context.Response.StatusCode =
                (int)HttpStatusCode.NotFound;

            context.Response.Close();
        }

        internal Func<HttpListenerContext, Task>? Resolve(string method, string path)
        {
            method = method.ToUpperInvariant();
            return _routes.GetValueOrDefault((method == "HEAD" ? "GET" : method, NormalizePath(path))) ?? _fallback;
        }

        private static string NormalizePath(string path) =>
            path.Length > 1 ? path.TrimEnd('/') : "/";
    }
}
