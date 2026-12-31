using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

internal static class NetworkTests
{
    static int checks;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Network: " + label);
        ++checks;
    }

    // The fake proxy never forwards the request. HTTPS success is simulated only in the UI tests.
    static void Reject(string response, TestStatus expected)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(()=>{
                using (var client = listener.AcceptTcpClient())
                using (var stream = client.GetStream()) {
                    client.ReceiveTimeout = client.SendTimeout = 3000;
                    var request = new StringBuilder();
                    while (request.Length < 512 && !request.ToString().EndsWith("\r\n\r\n")) {
                        int b = stream.ReadByte();
                        if (b < 0) break;
                        request.Append((char)b);
                    }
                    if (response == null) {
                        try { stream.ReadByte(); } catch (IOException) { }
                    }
                    else {
                        byte[] bytes=Encoding.ASCII.GetBytes(response);
                        stream.Write(bytes,0,bytes.Length);
                        // Close after the first TLS byte, without proxying anything.
                        if (expected == TestStatus.Tls) stream.ReadByte();
                    }
                    return request.ToString();
                }
            });
            var r=ProxyTest.Run(port,1,response == null ? 600 : 4000);
            Check(server.Wait(5000) && server.Result ==
                "CONNECT chatgpt.com:443 HTTP/1.1\r\nHost: chatgpt.com:443\r\n\r\n","expected CONNECT only");
            Check(!r.Usable(port,1) && r.Status==expected,"expected "+expected+" received "+r.Status);
        } finally { listener.Stop(); }
    }
    internal static void Run()
    {
        Reject("\x05\x00",TestStatus.NotHttp);
        Reject("HTTP/1.1 407 Auth\r\n\r\n",TestStatus.Authentication);
        Reject("HTTP/1.0 502 Bad Gateway\r\n\r\n",TestStatus.Rejected);
        Reject("HTTP/1.1 2000 Invalid\r\n\r\n",TestStatus.NotHttp);
        Reject("HTTP/1.1 200 OK\r\nX: "+new string('a',8200)+"\r\n\r\n",TestStatus.NotHttp);
        Reject("HTTP/1.1 200 OK\r\n\r\n",TestStatus.Tls);
        Reject(null,TestStatus.Timeout);
        Check(ProxyTest.Run(0,42).Status==TestStatus.Unavailable,"port range");
        Check(ProxyTest.Run(1234,0).Status==TestStatus.Unavailable,"no owner");
        var ok=new TestResult(TestStatus.Valid,4321,55,1);
        Check(ok.Usable(4321,55) && !ok.Usable(4321,56) && !ok.Usable(4322,55),"scope of verification");
        Console.WriteLine("Network checks passed: "+checks);
    }
}
