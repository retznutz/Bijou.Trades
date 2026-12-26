using System.ComponentModel;

namespace Bijou.Trades.Core.Content;

/// <summary>A kind of page, defined by a YAML file in the types folder.</summary>
public sealed class ContentType
{
    /// <summary>File name without extension.</summary>
    [YamlDotNet.Serialization.YamlIgnore]
    public string Name { get; set; } = "";

    /// <summary>Name shown in the editor.</summary>
    public string Label { get; set; } = "";

    /// <summary>Folder new pages go in, which is also the start of their URL. Empty for the top level.</summary>
    public string Folder { get; set; } = "";

    /// <summary>schema.org type used for structured data.</summary>
    [DefaultValue("WebPage")]
    public string Schema { get; set; } = "WebPage";

    /// <summary>Fields beyond the ones every page has.</summary>
    public List<FieldDefinition> Fields { get; set; } = [];
}

/// <summary>One field of a content type.</summary>
public sealed class FieldDefinition
{
    /// <summary>Every supported field kind.</summary>
    public static readonly string[] Kinds =
        ["text", "textarea", "markdown", "number", "toggle", "date", "select", "tags", "image", "reference", "group"];

    /// <summary>Front matter key.</summary>
    public string Name { get; set; } = "";

    /// <summary>Name shown in the editor and default templates.</summary>
    public string Label { get; set; } = "";

    /// <summary>One of <see cref="Kinds"/>.</summary>
    public string Kind { get; set; } = "text";

    /// <summary>Whether a published page must have it.</summary>
    public bool Required { get; set; }

    /// <summary>Hint shown under the control.</summary>
    [DefaultValue("")]
    public string Help { get; set; } = "";

    /// <summary>False keeps the field out of public Markdown.</summary>
    [DefaultValue(true)]
    public bool Ai { get; set; } = true;

    /// <summary>Choices for a select.</summary>
    public List<string> Options { get; set; } = [];

    /// <summary>For a reference, the only content type it may point to.</summary>
    [DefaultValue("")]
    public string Of { get; set; } = "";

    /// <summary>For a group, the fields of each entry.</summary>
    public List<FieldDefinition> Fields { get; set; } = [];
}
