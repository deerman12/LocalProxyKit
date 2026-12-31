using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal enum TestStatus { Valid, Unavailable, NotHttp, Authentication, Rejected, Tls, Timeout, Changed }

internal sealed class TestResult
{
    internal readonly TestStatus Status;
    internal readonly int Port, Pid;
    internal readonly long Milliseconds;
    readonly Stopwatch age = Stopwatch.StartNew();

    internal TestResult(TestStatus status, int port, int pid, long ms)
    {
        Status = status;
        Port = port;
        Pid = pid;
        Milliseconds = ms;
    }

    internal bool Usable(int port, int pid)
    {
        return Status == TestStatus.Valid && Port == port && pid > 0 && Pid == pid
            && age.Elapsed < TimeSpan.FromMinutes(1);
    }
}

// Only a user action calls this method. The destination is fixed and independent of the profile.
internal static class ProxyTest
{
    const string Target = "chatgpt.com";
    const int HeaderLimit = 8192;
    static readonly byte[] Request = Encoding.ASCII.GetBytes(
        "CONNECT " + Target + ":443 HTTP/1.1\r\nHost: " + Target + ":443\r\n\r\n");

    internal static TestResult Run(int port, int pid, int timeoutMs = 10000)
    {
        if (pid <= 0 || port < 1 || port > 65535)
            return new TestResult(TestStatus.Unavailable, port, pid, 0);
        var elapsed = Stopwatch.StartNew();
        TestStatus status = TestStatus.Unavailable;
        using (var client = new TcpClient(AddressFamily.InterNetwork))
        using (var timeout = new CancellationTokenSource(timeoutMs))
        using (timeout.Token.Register(() => client.Close()))
        {
            try {
                // Let the overall deadline fire first. The socket timeout is a fallback.
                client.SendTimeout = client.ReceiveTimeout = timeoutMs + 500;
                client.Connect(IPAddress.Loopback, port);
                status = TestStatus.NotHttp;
                using (NetworkStream stream = client.GetStream()) {
                    stream.Write(Request, 0, Request.Length);
                    status = ReadResponse(stream);
                    if (status == TestStatus.Valid) {
                        status = TestStatus.Tls;
                        using (var tls = new SslStream(stream, false)) {
                            // Schannel validates the certificate and hostname. No application data follows.
                            tls.AuthenticateAsClient(Target, null, SslProtocols.None, false);
                            if (tls.IsAuthenticated && tls.IsEncrypted) status = TestStatus.Valid;
                        }
                    }
                }
            } catch (AuthenticationException) { status = TestStatus.Tls; }
              catch (IOException ex) {
                  var socket = ex.GetBaseException() as SocketException;
                  if (socket != null && socket.SocketErrorCode == SocketError.TimedOut) status = TestStatus.Timeout;
              }
              catch (SocketException ex) {
                  if (ex.SocketErrorCode == SocketError.TimedOut) status = TestStatus.Timeout;
              }
              catch (ObjectDisposedException) { }
              catch (InvalidOperationException) { }
            if (timeout.IsCancellationRequested || elapsed.ElapsedMilliseconds >= timeoutMs)
                status = TestStatus.Timeout;
        }
        return new TestResult(status, port, pid, elapsed.ElapsedMilliseconds);
    }

    static TestStatus ReadResponse(Stream stream)
    {
        var buf = new byte[HeaderLimit];
        int count = 0;
        while (count < buf.Length) {
            int n = stream.Read(buf, count, buf.Length-count);
            if (n <= 0) return TestStatus.NotHttp;
            count += n;
            if (buf[0] != 'H') return TestStatus.NotHttp;
            for (int i = Math.Max(3, count-n); i < count; i++) {
                if (buf[i-3]!=13 || buf[i-2]!=10 || buf[i-1]!=13 || buf[i]!=10) continue;
                string header = Encoding.ASCII.GetString(buf, 0, i+1);
                var m = Regex.Match(header, @"^HTTP/1\.[01] ([0-9]{3})(?: |\r\n)");
                if (!m.Success) return TestStatus.NotHttp;
                if (m.Groups[1].Value == "407") return TestStatus.Authentication;
                return m.Groups[1].Value[0] == '2' ? TestStatus.Valid : TestStatus.Rejected;
            }
        }
        return TestStatus.NotHttp;
    }
}
