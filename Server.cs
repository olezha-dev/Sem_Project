using System;
using System.Diagnostics.Metrics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using project;

namespace project.Server
{
    public class Server
    {
        private readonly HttpListener _listener;
        private readonly Router _router;

        public Server(string url, Router router)
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add(url);
            Console.WriteLine("запуск сервера с хостом \"http://localhost:8080/\"");
            _router = router;
        }

        public async Task StartAsync(
            CancellationToken cancellationToken)
        {
            _listener.Start();

            Console.WriteLine(
                "HTTP-сервер запущен: " +
                string.Join(", ", _listener.Prefixes)
            );

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    HttpListenerContext context;

                    try
                    {
                        context = await _listener.GetContextAsync()
                            .WaitAsync(cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (HttpListenerException)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            break;

                        throw;
                    }
                    _ = ProcessRequestAsync(context);
                }
            }
            finally
            {
                if (_listener.IsListening)
                    _listener.Stop();

                _listener.Close();

                Console.WriteLine("HTTP-сервер остановлен");
            }
        }

        private async Task ProcessRequestAsync(
            HttpListenerContext context)
        {
            try
            {
                await _router.HandleAsync(context);
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Ошибка обработки запроса: {ex}"
                );

                try
                {
                    context.Response.StatusCode = 500;
                    context.Response.ContentType =
                        "text/plain; charset=utf-8";

                    byte[] data = System.Text.Encoding.UTF8.GetBytes(
                        "Внутренняя ошибка сервера"
                    );

                    await context.Response.OutputStream.WriteAsync(
                        data, 0, data.Length
                    );
                }
                catch
                {
                }
                finally
                {
                    context.Response.Close();
                }
            }
        }
    }
}
