using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Mxm.Core;

// Append-only, exact research audit trace. Compress only completed chunks;
// the mutable tail and all live financial decision state remain native.
internal sealed class NativeLosslessResearchTrace<T> : IEnumerable<T>
{
    const int ChunkSize=256;
    readonly List<T> tail=new();
    readonly List<byte[]> chunks=new();
    bool compact;
    public int Count {get;private set;}
    public long CompressedBytes=>chunks.Sum(x=>(long)x.Length);
    public void EnableCompaction()
    {
        if(compact)return;
        var saved=tail.ToArray();tail.Clear();tail.TrimExcess();Count=0;compact=true;
        AddRange(saved);
    }
    public void Add(T item)
    {
        tail.Add(item);Count++;
        if(compact&&tail.Count==ChunkSize)
        {
            using var memory=new MemoryStream();
            using(var zip=new GZipStream(memory,CompressionLevel.Fastest,true))
                JsonSerializer.Serialize(zip,tail);
            chunks.Add(memory.ToArray());
            tail.Clear();
        }
    }
    public void AddRange(IEnumerable<T> items)
    {
        if(!compact&&items is ICollection<T> values){tail.AddRange(values);Count+=values.Count;return;}
        foreach(var item in items)Add(item);
    }
    public T[] ToArray()
    {
        if(!compact)return tail.ToArray();
        var result=new T[Count];int offset=0;
        foreach(var item in this)result[offset++]=item;
        if(offset!=Count)throw new InvalidDataException("RESEARCH_TRACE_COUNT");
        return result;
    }
    public IEnumerator<T> GetEnumerator()
    {
        foreach(var bytes in chunks)
        {
            using var memory=new MemoryStream(bytes,false);
            using var zip=new GZipStream(memory,CompressionMode.Decompress);
            var rows=JsonSerializer.Deserialize<T[]>(zip)??throw new InvalidDataException("RESEARCH_TRACE_CHUNK");
            if(rows.Length!=ChunkSize)throw new InvalidDataException("RESEARCH_TRACE_CHUNK_COUNT");
            foreach(var row in rows)yield return row;
        }
        foreach(var row in tail)yield return row;
    }
    IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
}
