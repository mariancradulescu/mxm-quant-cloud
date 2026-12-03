using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mxm.Core;

// Historical books contain serialized sub-ledgers. A long replay can exceed
// the JSON writer's single-token limit while all of the underlying data is valid.
internal static class NativeHistoricalCheckpointJson
{
    internal const int ChunkCharacters = 8 * 1024 * 1024;
    internal static readonly JsonSerializerOptions Options = new() { Converters = { new CheckpointStringConverter() } };

    // Research V2 stores Core and compressed traces as objects, rather than
    // successively escaped JSON strings. Flush each property/array element so
    // the writer buffer follows the largest element, not the complete archive.
    internal static void WriteProperties(Utf8JsonWriter writer,object value)
    {
        writer.WriteStartObject();
        foreach(var property in value.GetType().GetProperties(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public))
        {
            var ignore=System.Reflection.CustomAttributeExtensions.GetCustomAttribute<JsonIgnoreAttribute>(property);
            object? item=property.GetValue(value);
            if(ignore?.Condition==JsonIgnoreCondition.Always||
               ignore?.Condition==JsonIgnoreCondition.WhenWritingNull&&item is null||
               ignore?.Condition==JsonIgnoreCondition.WhenWritingDefault&&
                   (item is null||property.PropertyType.IsValueType&&Equals(item,Activator.CreateInstance(property.PropertyType))))continue;
            string name=System.Reflection.CustomAttributeExtensions.GetCustomAttribute<JsonPropertyNameAttribute>(property)?.Name??property.Name;
            writer.WritePropertyName(name);
            WriteBoundedValue(writer,item,property.PropertyType);
            writer.Flush();
        }
        writer.WriteEndObject();writer.Flush();
    }
    static void WriteBoundedValue(Utf8JsonWriter writer,object? value,Type type)
    {
        if(value is Ucp1Checkpoint or NativeOriginalDecisionMemory.Archive or
            NativeLosslessResearchTrace<LedgerEvent>.Snapshot or
            NativeLosslessResearchTrace<Ucp1CurvePoint>.Snapshot or
            NativeLosslessResearchTrace<NativeOriginalDecisionReceipt>.Snapshot)
            WriteProperties(writer,value);
        else if(value is Array array&&value is not byte[])
        {
            writer.WriteStartArray();
            foreach(var item in array)
            {
                WriteBoundedValue(writer,item,type.GetElementType()!);writer.Flush();
            }
            writer.WriteEndArray();
        }
        else JsonSerializer.Serialize(writer,value,type,Options);
    }

    // Serialize each compressed JSONL record straight into the destination.
    // Avoid the additional full UTF-16 JSON string produced by Serialize(value).
    internal static void WriteJsonLine<T>(System.IO.Stream stream,T value)
    {
        JsonSerializer.Serialize(stream,value,Options);
        stream.WriteByte(10);
    }

    // Keep the historical observer wire schema and ordering, but never build
    // an array containing all serialized active episode books in memory.
    internal static void WriteObserver<TLabel,TEpisode>(System.IO.Stream stream,long observedThrough,
        int maxConcurrent,int maxConcurrentEpisodes,System.Collections.Generic.Dictionary<string,int> counts,
        System.Collections.Generic.IEnumerable<TLabel> labels,
        System.Collections.Generic.IEnumerable<TEpisode> episodes,
        System.Collections.Generic.IEnumerable<int> freeSlots)
    {
        using var writer=new Utf8JsonWriter(stream);
        writer.WriteStartObject();
        writer.WriteNumber("ObservedThrough",observedThrough);
        writer.WriteNumber("MaxConcurrent",maxConcurrent);
        writer.WriteNumber("MaxConcurrentEpisodes",maxConcurrentEpisodes);
        writer.WritePropertyName("Counts");JsonSerializer.Serialize(writer,counts,Options);
        writer.WritePropertyName("Labels");writer.WriteStartArray();
        foreach(var label in labels){JsonSerializer.Serialize(writer,label,Options);writer.Flush();}
        writer.WriteEndArray();
        writer.WritePropertyName("Episodes");writer.WriteStartArray();
        foreach(var episode in episodes){JsonSerializer.Serialize(writer,episode,Options);writer.Flush();}
        writer.WriteEndArray();
        writer.WritePropertyName("FreeSlots");JsonSerializer.Serialize(writer,freeSlots,Options);
        writer.WriteEndObject();writer.Flush();
    }

    public sealed class CheckpointStringConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            if(reader.TokenType==JsonTokenType.String)return reader.GetString()!;
            if(reader.TokenType!=JsonTokenType.StartArray)throw new JsonException("Invalid checkpoint text");
            var value=new StringBuilder();
            while(reader.Read()&&reader.TokenType==JsonTokenType.String)
                value.Append(reader.GetString());
            if(reader.TokenType!=JsonTokenType.EndArray||value.Length==0)
                throw new JsonException("Invalid checkpoint text fragments");
            return value.ToString();
        }

        public override void Write(Utf8JsonWriter writer,string value,JsonSerializerOptions options)
        {
            if(value.Length<=ChunkCharacters)
            {
                writer.WriteStringValue(value);
                return;
            }
            writer.WriteStartArray();
            for(int start=0;start<value.Length;)
            {
                int length=Math.Min(ChunkCharacters,value.Length-start);
                if(start+length<value.Length&&char.IsHighSurrogate(value[start+length-1]))length--;
                writer.WriteStringValue(value.AsSpan(start,length));
                writer.Flush();
                start+=length;
            }
            writer.WriteEndArray();
        }

        public override string ReadAsPropertyName(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
            =>reader.GetString()!;

        public override void WriteAsPropertyName(Utf8JsonWriter writer,string value,JsonSerializerOptions options)
            =>writer.WritePropertyName(value);
    }
}
