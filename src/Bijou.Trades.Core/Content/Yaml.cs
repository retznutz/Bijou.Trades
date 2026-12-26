using System.Globalization;
using System.Text.Json;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.EventEmitters;
using YamlDotNet.Serialization.NamingConventions;

namespace Bijou.Trades.Core.Content;

/// <summary>YAML reading and writing with predictable plain values: string, bool, long, decimal, list, dictionary.</summary>
public static class Yaml
{
    private static readonly ISerializer Writer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .WithQuotingNecessaryStrings()
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitDefaults | DefaultValuesHandling.OmitEmptyCollections)
        .WithEventEmitter(next => new MultilineEmitter(next))
        .DisableAliases()
        .Build();

    private static readonly IDeserializer Reader = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    /// <summary>Reads a document into a typed object.</summary>
    public static T Read<T>(string yaml) where T : new() => Reader.Deserialize<T>(yaml) ?? new T();

    /// <summary>Writes any object or plain value.</summary>
    public static string Write(object value) => Writer.Serialize(value);

    /// <summary>Reads a mapping into plain values.</summary>
    public static Dictionary<string, object?> ReadMap(string yaml) =>
        Root(yaml) is { } root ? (Dictionary<string, object?>)ToPlain(root)! : [];

    /// <summary>
    /// Replaces top-level keys in a mapping. Text belonging to keys that did not change, including comments and
    /// keys the CMS knows nothing about, is kept exactly. A null value removes the key.
    /// </summary>
    public static string Patch(string yaml, IReadOnlyDictionary<string, object?> updates)
    {
        var text = yaml.Length > 0 && !yaml.EndsWith('\n') ? yaml + "\n" : yaml;
        var keys = Root(text)?.Children.Select(c => (Name: ((YamlScalarNode)c.Key).Value!, Start: (int)c.Key.Start.Index)).ToList() ?? [];
        var current = ReadMap(text);
        var result = new System.Text.StringBuilder(keys.Count > 0 ? text[..keys[0].Start] : text);
        for (var i = 0; i < keys.Count; i++)
        {
            var (name, start) = keys[i];
            var end = i + 1 < keys.Count ? keys[i + 1].Start : text.Length;
            if (!updates.TryGetValue(name, out var value) || Same(current[name], value))
            {
                result.Append(text, start, end - start);
            }
            else if (value is not null)
            {
                result.Append(Entry(name, value));
            }
        }

        foreach (var (name, value) in updates.Where(u => u.Value is not null && !current.ContainsKey(u.Key)))
        {
            result.Append(Entry(name, value!));
        }

        return result.ToString();
    }

    /// <summary>Converts JSON from the editor into the same plain values YAML produces.</summary>
    public static object? FromJson(JsonElement json) => json.ValueKind switch
    {
        JsonValueKind.String => json.GetString()!.Replace("\r\n", "\n"),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => json.TryGetInt64(out var whole) ? whole : json.GetDecimal(),
        JsonValueKind.Array => json.EnumerateArray().Select(FromJson).ToList(),
        JsonValueKind.Object => json.EnumerateObject().ToDictionary(p => p.Name, p => FromJson(p.Value)),
        _ => null
    };

    private static string Entry(string name, object value) => Write(new Dictionary<string, object> { [name] = value });

    private static bool Same(object? a, object? b) =>
        (a is null && b is null) || (a is not null && b is not null && Write(a) == Write(b));

    private static YamlMappingNode? Root(string yaml)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        return stream.Documents.Count == 0 || stream.Documents[0].RootNode is YamlScalarNode { Value: null or "" }
            ? null
            : stream.Documents[0].RootNode as YamlMappingNode
              ?? throw new YamlException("Expected a list of 'name: value' settings.");
    }

    private static object? ToPlain(YamlNode node) => node switch
    {
        YamlMappingNode map => map.Children.ToDictionary(c => ((YamlScalarNode)c.Key).Value ?? "", c => ToPlain(c.Value)),
        YamlSequenceNode list => list.Children.Select(ToPlain).ToList(),
        YamlScalarNode { Style: ScalarStyle.Plain } scalar => ToScalar(scalar.Value),
        YamlScalarNode scalar => scalar.Value,
        _ => null
    };

    // A number is only treated as one when it prints back identically, so "007" and "1e3" stay text.
    private static object? ToScalar(string? text) => text switch
    {
        null or "" or "~" or "null" => null,
        "true" => true,
        "false" => false,
        _ when long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole)
            && whole.ToString(CultureInfo.InvariantCulture) == text => whole,
        _ when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            && number.ToString(CultureInfo.InvariantCulture) == text => number,
        _ => text
    };

    private sealed class MultilineEmitter(IEventEmitter next) : ChainedEventEmitter(next)
    {
        public override void Emit(ScalarEventInfo eventInfo, IEmitter emitter)
        {
            if (eventInfo.Source.Value is string text && text.Contains('\n'))
            {
                eventInfo.Style = ScalarStyle.Literal;
            }

            base.Emit(eventInfo, emitter);
        }
    }
}
