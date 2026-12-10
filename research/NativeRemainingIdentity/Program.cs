using System.Reflection;
using System.Text.Json;

if(args.Length!=1||Path.GetFileName(args[0])!="Mxm.Core.dll")throw new ArgumentException("NATIVE_IDENTITY_CORE_PATH");
var assembly=Assembly.LoadFrom(Path.GetFullPath(args[0]));
var type=assembly.GetType("Mxm.Core.NativeActionTargets",throwOnError:true)!;
var hash=type.GetMethod("Hash",BindingFlags.Public|BindingFlags.Static,new[]{typeof(object)})
    ??throw new InvalidOperationException("NATIVE_IDENTITY_METHOD");
Console.WriteLine("NATIVE_REMAINING_IDENTITY_READY");Console.Out.Flush();
while(Console.ReadLine() is string line)
{
    string value=JsonSerializer.Deserialize<string>(line)??throw new InvalidDataException("NATIVE_IDENTITY_STRING");
    string result=(string)(hash.Invoke(null,new object[]{value})??throw new InvalidDataException("NATIVE_IDENTITY_NULL"));
    if(result.Length!=64||!result.All(Uri.IsHexDigit))throw new InvalidDataException("NATIVE_IDENTITY_HASH");
    Console.WriteLine(result);Console.Out.Flush();
}
