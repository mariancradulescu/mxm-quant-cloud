using System.Collections;
using System.Text;
using System.Text.Json;

// Bounded memory I/O for genuine monetary facts, not an alternative ledger.
internal sealed class RecordJournal<T>:IEnumerable<T>,IDisposable
{
    readonly string path;readonly JsonSerializerOptions options;readonly StreamWriter writer;
    public long Count {get;private set;}
    public RecordJournal(string path,JsonSerializerOptions options)
    {
        this.path=path;this.options=options;Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        writer=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false),65536);
    }
    public void Add(T value){writer.WriteLine(JsonSerializer.Serialize(value,options));Count++;}
    public IEnumerator<T> GetEnumerator()
    {
        writer.Flush();
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,65536);
        using var reader=new StreamReader(stream);
        while(reader.ReadLine() is string line)yield return JsonSerializer.Deserialize<T>(line,options)!;
    }
    IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
    public void Dispose()=>writer.Dispose();
}
