using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// Unity's vector structs expose computed properties, and v.normalized.normalized == v.normalized, so
/// Newtonsoft's reference loop detection throws as soon as it walks into one. The Newtonsoft that
/// shipped with com.unity.nuget.newtonsoft-json 3.0.2 left those properties out on its own; 3.2.2 does
/// not, which is what broke saving. Writing the components by hand keeps the on-disk format identical
/// to every save file and room data file already out there.
///
/// Do NOT "fix" this with a resolver that sets IgnoreSerializableAttribute = false. That switches
/// [Serializable] types to BinaryFormatter semantics, where Newtonsoft builds objects with
/// FormatterServices.GetUninitializedObject - constructors and field initializers never run, so every
/// field missing from an older save loads as null.
/// </summary>
public static class JsonSettings
{
    public static readonly IList<JsonConverter> converters = new List<JsonConverter>
    {
        new Vector2JsonConverter(),
        new Vector3JsonConverter(),
    };

    /// <summary>Skips whatever it cannot read, so a bad value loses that value and not the whole file.</summary>
    public static readonly JsonSerializerSettings read = new()
    {
        Converters = converters,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        Error = (_, e) => e.ErrorContext.Handled = true,
    };

    /// <summary>Shared - safe to reuse across threads as long as nothing mutates it.</summary>
    public static readonly JsonSerializerSettings write = new()
    {
        NullValueHandling = NullValueHandling.Ignore,
        Converters = converters,
    };
}

public class Vector3JsonConverter : JsonConverter
{
    public override bool CanConvert(Type objectType) =>
        objectType == typeof(Vector3) || objectType == typeof(Vector3?);

    public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
    {
        var vector = (Vector3)value;
        writer.WriteStartObject();
        writer.WritePropertyName("x");
        writer.WriteValue(vector.x);
        writer.WritePropertyName("y");
        writer.WriteValue(vector.y);
        writer.WritePropertyName("z");
        writer.WriteValue(vector.z);
        writer.WriteEndObject();
    }

    public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Null)
        {
            return objectType == typeof(Vector3?) ? (object)null : Vector3.zero;
        }

        var json = JObject.Load(reader);
        return new Vector3(json.Value<float>("x"), json.Value<float>("y"), json.Value<float>("z"));
    }
}

public class Vector2JsonConverter : JsonConverter
{
    public override bool CanConvert(Type objectType) =>
        objectType == typeof(Vector2) || objectType == typeof(Vector2?);

    public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
    {
        var vector = (Vector2)value;
        writer.WriteStartObject();
        writer.WritePropertyName("x");
        writer.WriteValue(vector.x);
        writer.WritePropertyName("y");
        writer.WriteValue(vector.y);
        writer.WriteEndObject();
    }

    public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Null)
        {
            return objectType == typeof(Vector2?) ? (object)null : Vector2.zero;
        }

        var json = JObject.Load(reader);
        return new Vector2(json.Value<float>("x"), json.Value<float>("y"));
    }
}
