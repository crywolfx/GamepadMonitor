using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

[assembly:AssemblyTitle("星枢 ORBIT")]
[assembly:AssemblyProduct("星枢 ORBIT")]
[assembly:AssemblyVersion("5.0.0.0")]
[assembly:AssemblyFileVersion("5.0.0.0")]

namespace PadWatch {
internal static class EmbeddedSDL {
    const string Expected="6CFFCF8ABEA2D0368AC7685E1E9BDF02A4F8D02BC33F623801F5898DE70C9AA1";
    static bool Valid(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using(var input=File.OpenRead(path))
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==Expected;
    }
    static void Unpack(string name){
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name);
        if(File.Exists(path))return;
        using(Stream resource=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){
            if(resource==null)throw new FileNotFoundException(name);
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))resource.CopyTo(output);
                if(name=="SDL3.dll" && !Valid(temp))throw new InvalidDataException(name);
                if(!File.Exists(path))File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    internal static bool Ready(){
        Unpack("SDL3-LICENSE.txt");Unpack("SDL3.dll");
        return Valid(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SDL3.dll"));
    }
}
}
