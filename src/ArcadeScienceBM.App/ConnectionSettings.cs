using System.Security.Cryptography;
using System.Text.Json;

namespace ArcadeScienceBM.App;

internal sealed record ConnectionSettings(string Endpoint,string ReadKey,string ActionKey);
internal static class SettingsStore
{
    private static readonly string PathName=Path.Combine(AppContext.BaseDirectory,"connection.dat");
    private static readonly string LegacyPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArcadeScienceBM","connection.dat");
    public static ConnectionSettings Load()
    {
        bool migrate=!File.Exists(PathName)&&File.Exists(LegacyPath);
        var source=migrate?LegacyPath:PathName;
        if(!File.Exists(source))return new("http://127.0.0.1:5000",
            Environment.GetEnvironmentVariable("Interceptor__ReadKey")??"",
            Environment.GetEnvironmentVariable("Interceptor__ActionKey")??"");
        byte[] plain=ProtectedData.Unprotect(File.ReadAllBytes(source),null,DataProtectionScope.CurrentUser);
        try
        {
            var settings=JsonSerializer.Deserialize<ConnectionSettings>(plain)??throw new InvalidDataException("Пустые настройки.");
            if(migrate)Save(settings);
            return settings;
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    public static void Save(ConnectionSettings settings)
    {
        if(!Uri.TryCreate(settings.Endpoint,UriKind.Absolute,out var uri)||!uri.IsLoopback||
            uri.Scheme is not ("http" or "https")||uri.AbsolutePath!="/"||uri.Query.Length>0||uri.Fragment.Length>0||uri.UserInfo.Length>0)
            throw new InvalidOperationException("Укажите локальный HTTP(S) адрес InterceptorTGUI без пути.");
        byte[] plain=JsonSerializer.SerializeToUtf8Bytes(settings);
        string temporary=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            var encrypted=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
            File.WriteAllBytes(temporary,encrypted);
            File.Move(temporary,PathName,true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if(File.Exists(temporary))File.Delete(temporary);
        }
    }
}
