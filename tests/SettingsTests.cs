using System;
using System.IO;
using System.Linq;
using System.Text;

internal static class SettingsTests
{
    static int checks;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Settings: " + label);
        ++checks;
    }
    static void Refuse(Action action, string label)
    {
        try { action(); }
        catch (InvalidOperationException) { ++checks; return; }
        throw new Exception("Unsafe change allowed: " + label);
    }
    static string Env(string text, int port)
    {
        bool replaces;
        return Settings.Env(text,port,out replaces);
    }
    static void TextTests()
    {
        StorePathTests();
        const int p = 7890;
        const string generated = "HTTP_PROXY=\"http://127.0.0.1:7890\"\r\n" +
            "HTTPS_PROXY=\"http://127.0.0.1:7890\"\r\nNO_PROXY=\"localhost,127.0.0.1,::1\"\r\n";
        Check(Env("",p) == generated,"only three keys on first setup");
        Check(Env(generated,p) == generated,"repeated setup");
        Refuse(()=>Env("",0),"zero port");
        Refuse(()=>Settings.Preferences("{}",65536),"large port");
        Refuse(()=>Env("A=\"line\nHTTP_PROXY=http://localhost:123\nb\"",p),"multiline data");
        Refuse(()=>Env("NO_PROXY=*",p),"global bypass");
        Refuse(()=>Env("HTTPS_PROXY=https://private.invalid/",p),"remote proxy");
        Refuse(()=>Env("http_proxy=socks5://localhost:1234",p),"non-HTTP proxy");
        Refuse(()=>Env("http_proxy=$CUSTOM_PROXY",p),"indirect proxy");
        Refuse(()=>Env("http_proxy=http://localhost:7890\rKEEP=value",p),"ambiguous line endings");
        const string old = "\uFEFF# comment\nexport http_proxy='http://localhost:7897' # KEEP\n" +
            "ALL_PROXY=http://127.0.0.1:7897\nNO_PROXY=example.invalid,localhost\nKEEP=unchanged\n";
        bool changed;
        string next = Settings.Env(old,p,out changed);
        Check(changed && next.StartsWith("\uFEFF# comment\nexport http_proxy=\"http://127.0.0.1:7890\" # KEEP\n"),
            "confirm changing local port and preserve prefix");
        Check(next.Contains("NO_PROXY=\"example.invalid,localhost,127.0.0.1,::1\"") &&
              next.Contains("ALL_PROXY=\"http://127.0.0.1:7890\""),"custom bypass and local aliases");
        Check(Settings.UndoEnv(next,old,p) == old,"BOM and line endings on undo");
        Check(Settings.UndoEnv(next + "USER_EDIT=yes\n",old,p) == old + "USER_EDIT=yes\n","later env edits");
        const string repeated = "http_proxy=http://localhost:10809\nHTTP_PROXY=http://localhost:12345\nLAST=ok\n";
        string replaced = Env(repeated,p);
        Check(Env(replaced,p) == replaced && Settings.UndoEnv(replaced+"NEW=ok\n",repeated,p) == repeated+"NEW=ok\n",
            "duplicate local proxies preserve their individual values on undo");
        Refuse(()=>Settings.UndoEnv(next.Replace(":7890",":1234"),old,p),"manually changed proxy");
        const string nested = "{\"n\":123456789012345678901234567890,\"nested\":[{\"proxy\":\"keep\"},true,-2.5e-2,null],\"text\":\"}\\\"{\"}";
        string configured = Settings.Preferences(nested,p);
        Check(configured.StartsWith(nested.Substring(0,nested.Length-1) + ",\"proxy\":") &&
              configured.Contains("http://127.0.0.1:7890"),"JSON values and nested proxy untouched");
        Check(Settings.UndoPreferences(configured,nested,p) == nested,"exact undo");
        string legacy = configured.Replace("<local>",@"\u003clocal\u003e").Replace("proxy\":{","pr\\u006fxy\":{");
        Check(Settings.Preferences(legacy,p)==legacy && Settings.UndoPreferences(legacy,nested,p)==nested,
            "escaped Chromium keys and v2 bypass list");
        const string format = "\uFEFF{\n  \"a\": 1\n}\r\n";
        Check(Settings.UndoPreferences(Settings.Preferences(format,p),format,p)==format,"BOM and whitespace in JSON");
        string proxy = Settings.Preferences("{}",p).TrimStart('{');
        proxy = proxy.Substring(0,proxy.Length-1);
        Check(Settings.UndoPreferences("{"+proxy+",\"new\":true}",nested,p) == "{\"new\":true}","proxy moved first");
        Check(Settings.UndoPreferences("{\"a\":1,"+proxy+",\"b\":2}",nested,p) == "{\"a\":1,\"b\":2}","proxy moved middle");
        Check(Settings.UndoPreferences(configured.Insert(1,"\"x\":1,"),nested,p)==nested.Insert(1,"\"x\":1,"),"later profile edits");
        Refuse(()=>Settings.UndoPreferences(configured.Replace(":7890",":8080"),nested,p),"changed profile proxy");
        const string sameServer = "{\"proxy\":{\"mode\":\"fixed_servers\",\"server\":\"http://127.0.0.1:7890\"";
        foreach (string bypass in new[]{"",",\"bypass_list\":\"*\"",",\"bypass_list\":\"*.example.invalid\"",
                                      ",\"bypass_list\":null",",\"bypass_list\":[\"*\"]"}) {
            string custom = sameServer + bypass + "}}";
            Refuse(()=>Settings.Preferences(custom,p),"custom or absent bypass rules");
            Refuse(()=>Settings.UndoPreferences(custom,"{}",p),"keep custom bypass rules on undo");
        }
        Refuse(()=>Settings.Preferences(configured.Replace("\"mode\":","\"extra\":true,\"mode\":"),p),
            "unknown proxy options");
        foreach (string invalid in new[]{"", "[]", "{bad}", "{\"a\":true,}", "{\"x\":01}", "{\"z\":1} extra",
            "{\"proxy\":null}", "{\"proxy\":{\"mode\":\"system\"}}", "{\"pr\\u006fxy\":{},\"proxy\":{}}",
            "{\"data\":\"\\uZZZZ\"}", "{\"a\":false,\"a\":true}"})
            Refuse(()=>Settings.Preferences(invalid,p),"invalid JSON or existing proxy");
    }

    static byte[] MountPoint(string name)
    {
        byte[] target=Encoding.Unicode.GetBytes(name);
        var data=new byte[16+target.Length];
        BitConverter.GetBytes(0xA0000003u).CopyTo(data,0);
        BitConverter.GetBytes((ushort)(data.Length-8)).CopyTo(data,4);
        BitConverter.GetBytes((ushort)target.Length).CopyTo(data,10);
        target.CopyTo(data,16);
        return data;
    }
    static void StorePathTests()
    {
        const string sid="S-1-5-21-100";
        const string path=@"D:\WpSystem\"+sid+@"\AppData\Local\Packages\OpenAI.Codex_2p2nqsd0c76g0\LocalCache";
        const string name=@"\??\"+path;
        var valid=MountPoint(name);
        Check(PackagePath.Decode(valid,valid.Length,sid)==path,"Store LocalCache junction");
        Refuse(()=>PackagePath.Decode(valid,valid.Length,"S-1-5-21-101"),"different account");
        Refuse(()=>PackagePath.Decode(valid,valid.Length-1,sid),"truncated buffer");
        foreach(var s in new[]{name+@"\..",name.Replace("OpenAI.Codex","Other"),name.Replace("WpSystem","Other"),
                              name.Replace("D:",@"UNC\host\share"),path}) {
            var data=MountPoint(s);
            Refuse(()=>PackagePath.Decode(data,data.Length,sid),"invalid target");
        }
        valid[0]=12;
        Refuse(()=>PackagePath.Decode(valid,valid.Length,sid),"refuse arbitrary symbolic links");
    }

    static void FileTests(string dir)
    {
        string f = Path.Combine(dir,"Preferences"), e = Path.Combine(dir,".env");
        var cfg = new Configuration(f,e);
        Func<bool> closed = ()=>false;
        Refuse(()=>cfg.Prepare(7890,false),"no app profile");
        File.WriteAllText(f,"{}");
        Directory.CreateDirectory(e);
        try { Refuse(()=>cfg.Prepare(7890,false),"directory occupies env path"); }
        finally { Directory.Delete(e,false); }
        var plan=cfg.Prepare(7890,false);
        Check(plan.Files.Count==2 && plan.Changes(f) && plan.Changes(e) &&
              !cfg.CanUndo && !File.Exists(e),"read-only preview");
        Check(plan.SameAs(cfg.Prepare(7890,false)) && !plan.SameAs(cfg.Prepare(7897,false)),"plan comparison");
        Refuse(()=>Configuration.Commit(plan,()=>true),"app open");
        int call=0;
        Refuse(()=>Configuration.Commit(plan,()=>++call==3),"app opens before second write");
        Check(File.ReadAllText(f)=="{}" && !File.Exists(e) && !cfg.CanUndo,"roll back first write");
        File.WriteAllText(e,"USER_SETTING=1");
        Refuse(()=>Configuration.Commit(plan,closed),"concurrent edit");
        Check(File.ReadAllText(e)=="USER_SETTING=1" && !cfg.CanUndo,"retain concurrent edit");
        File.Delete(e);
        Configuration.Commit(cfg.Prepare(7890,false),closed);
        Check(cfg.CanUndo && cfg.Prepare(7890,false).Files.Count==0,"backups and idempotence");
        Refuse(()=>cfg.Prepare(7897,false),"undo before change of port");
        string pairF=f+".codex-native-v3-7890-both.bak", pairE=e+".codex-native-v3-7890-both-new.bak";
        Check(File.Exists(pairF) && File.Exists(pairE),"v3 tags a two-file change on both backups");
        File.Delete(pairE);
        Refuse(()=>cfg.Prepare(0,true),"missing second backup");
        Refuse(()=>cfg.Prepare(7890,false),"do not hide an orphaned pair on reapply");
        File.WriteAllText(e+".codex-native-v3-7897-both-new.bak","");
        Refuse(()=>cfg.Prepare(0,true),"different ports in backup pair");
        File.Delete(e+".codex-native-v3-7897-both-new.bak");
        File.WriteAllText(e+".codex-native-v2-7890-new.bak","");
        Refuse(()=>cfg.Prepare(0,true),"v2 cannot substitute for a missing v3 partner");
        File.Delete(e+".codex-native-v2-7890-new.bak");
        File.WriteAllText(pairE,"");
        File.Delete(pairF);
        Refuse(()=>cfg.Prepare(0,true),"missing first backup");
        Check(File.ReadAllText(f)==Settings.Preferences("{}",7890) && File.ReadAllText(e)==Env("",7890),
            "incomplete pair left both active files untouched");
        File.WriteAllText(pairF,"{}");
        Configuration.Commit(cfg.Prepare(0,true),closed);
        Check(!File.Exists(e) && File.ReadAllText(f)=="{}" && !cfg.CanUndo,"offline undo");
        Configuration.Commit(cfg.Prepare(7890,false),closed);
        File.WriteAllText(e,"");
        Configuration.Commit(cfg.Prepare(0,true),closed);
        Check(File.Exists(e) && File.ReadAllText(e)=="","keep a manually emptied .env");
        Configuration.Commit(cfg.Prepare(7890,false),closed);
        Configuration.Commit(cfg.Prepare(0,true),closed);
        Check(File.Exists(e) && File.ReadAllText(e)=="","keep an originally empty .env");
        const string edited = "KEEP=first\n";
        File.WriteAllText(e,edited,new UTF8Encoding(true));
        byte[] original=File.ReadAllBytes(e);
        Configuration.Commit(cfg.Prepare(7897,false),closed);
        Configuration.Commit(cfg.Prepare(0,true),closed);
        Check(File.ReadAllBytes(e).SequenceEqual(original),"byte-identical restoration");
        // v2 has no pair marker and can only restore the files with backups.
        File.WriteAllText(f,Settings.Preferences("{}",7897));
        File.WriteAllText(e,Env("",7897));
        File.WriteAllText(f+".codex-native-v2-7897.bak","{}");
        File.WriteAllText(e+".codex-native-v2-7897-new.bak","");
        File.WriteAllText(f+".codex-native-v3-7890.bak","{}");
        Refuse(()=>cfg.Prepare(0,true),"conflicting backup versions");
        File.Delete(f+".codex-native-v3-7890.bak");
        File.AppendAllText(e,"KEEP=second\n");
        Configuration.Commit(cfg.Prepare(0,true),closed);
        Check(File.ReadAllText(f)=="{}" && File.ReadAllText(e)=="KEEP=second\n" && !cfg.CanUndo,
            "undo v2 after later edits");
        File.WriteAllText(f,Settings.Preferences("{}",7897));
        File.WriteAllText(e,Env("",7897));
        File.WriteAllText(e+".codex-native-v2-7897-new.bak","");
        var legacySingle=cfg.Prepare(0,true);
        Check(legacySingle.Files.Count==1 && legacySingle.Changes(e),"v2 single backup scope");
        Configuration.Commit(legacySingle,closed);
        Check(!File.Exists(e) && File.ReadAllText(f)==Settings.Preferences("{}",7897),"v2 leaves unbacked profile alone");
        Configuration.Commit(cfg.Prepare(7897,false),closed);
        Check(File.Exists(e+".codex-native-v3-7897-new.bak"),"single env backup needs no partner");
        Configuration.Commit(cfg.Prepare(0,true),closed);
        Check(!File.Exists(e) && File.ReadAllText(f)==Settings.Preferences("{}",7897),"v3 leaves unbacked profile alone");
        File.WriteAllText(f,"{}");
        File.WriteAllText(e,Env("",7897));
        var single=cfg.Prepare(7897,false);
        Check(single.Files.Count==1 && !single.Changes(e),"matching env remains unowned");
        Configuration.Commit(single,closed);
        Check(File.Exists(f+".codex-native-v3-7897.bak"),"single profile backup needs no partner");
        Configuration.Commit(cfg.Prepare(0,true),closed);
        Check(File.ReadAllText(e)==Env("",7897),"preserve pre-existing settings");
        File.WriteAllText(e,"KEEP=x\n");
        Configuration.Commit(cfg.Prepare(7897,false),closed);
        string installed=File.ReadAllText(f);
        File.Delete(f);
        Refuse(()=>cfg.Prepare(0,true),"missing original");
        Check(cfg.CanUndo,"preserve only copy of missing file");
        File.WriteAllText(f,installed);
        File.WriteAllText(e,File.ReadAllText(e).Replace(":7897",":9999"));
        Refuse(()=>cfg.Prepare(0,true),"unrelated reconfiguration");
        Check(File.ReadAllText(f)==installed && cfg.CanUndo,"do not undo partially");
    }
    internal static void Run()
    {
        checks=0;
        TextTests();
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LocalProxyKit-tests-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { FileTests(dir); }
        finally {
            foreach (var file in new[]{"Preferences",".env"}) {
                string path = Path.Combine(dir,file);
                File.Delete(path);
                foreach (var suffix in new[]{"v2-7897","v2-7897-new","v2-7890-new","v3-7890","v3-7897","v3-7897-new",
                                            "v3-7890-both","v3-7890-both-new","v3-7897-both","v3-7897-both-new"})
                    File.Delete(path+".codex-native-"+suffix+".bak");
            }
            Directory.Delete(dir,false);
        }
        Console.WriteLine("Settings checks passed: "+checks);
    }
}
