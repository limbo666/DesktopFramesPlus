using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

internal static class JsonData
{
    internal static JToken Read(TextReader input)
    {
        // Dynamic records include user text and IDs. Keep JSON strings as strings.
        using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 };
        var token = JToken.Load(reader);
        while (reader.Read())
            if (reader.TokenType != JsonToken.Comment) throw new JsonReaderException("Unexpected data after the JSON record.");
        return token;
    }

    internal static JObject ReadObject(TextReader input) =>
        Read(input) as JObject ?? throw new JsonReaderException("Expected a JSON object.");

    internal static JToken ReadFrames(string text)
    {
        using var input = new StringReader(text);
        var token = Read(input);
        if (token is JObject || (token is JArray array && array.All(frame => frame is JObject))) return token;
        throw new JsonReaderException("Expected a frame object or an array of frame objects.");
    }

    internal static List<dynamic> FrameList(string text)
    {
        var records = ReadFrames(text);
        return records is JArray frames ? frames.Cast<dynamic>().ToList() : [records];
    }
}
