using System.Reflection;
using Bijou.Trades.Core.Content;
using Fluid;
using Fluid.Ast;
using Fluid.Values;
using Microsoft.Extensions.FileProviders;

namespace Bijou.Trades.Core.Rendering;

/// <summary>Parsed templates and theme assets.</summary>
public sealed class Theme
{
    private static readonly FluidParser Parser = CreateParser();
    private static readonly Dictionary<string, IFluidTemplate> Defaults = LoadDefaults();

    /// <summary>Where a render keeps the function behind the link filter, which depends on the settings and the format.</summary>
    public const string LinkKey = "link";

    private readonly Dictionary<string, IFluidTemplate> _templates = [];

    /// <summary>Asset path to version.</summary>
    public Dictionary<string, string> AssetVersions { get; } = [];

    /// <summary>Asset path to content.</summary>
    public Dictionary<string, byte[]> Assets { get; } = [];

    /// <summary>Settings shared by every render.</summary>
    public required TemplateOptions Options { get; init; }

    /// <summary>Reads a theme folder. A template with a mistake is reported and the default is used.</summary>
    public static Theme Load(string root, List<string> problems, Func<string, byte[]> read)
    {
        var partials = Path.Combine(root, "partials");
        Directory.CreateDirectory(partials);
        Theme? theme = null;
        theme = new Theme
        {
            Options = new TemplateOptionsBuilder()
                .WithMaxSteps(5_000_000)
                .WithFileProvider(new FileProviderTemplateFileProvider(new PhysicalFileProvider(partials)))
                .AddValueConverter(v => v is Raw raw ? StringValue.Create(raw.Text, false) : null!)
                .AddFilter("asset_url", (input, _, context) =>
                {
                    var name = input.ToStringValue(context);
                    return StringValue.Create($"/assets/{name}?v={theme!.AssetVersions.GetValueOrDefault(name, "0")}");
                })
                .AddFilter("link", (input, _, context) =>
                    ((Func<string, FluidValue>)context.AmbientValues[LinkKey])(input.ToStringValue(context)))
                .Build()
        };

        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var name = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (name.Split('/').Any(s => s.StartsWith('.')))
            {
                continue;
            }

            var bytes = read(file);
            if (name.StartsWith("assets/"))
            {
                theme.Assets[name[7..]] = bytes;
                theme.AssetVersions[name[7..]] = Page.HashOf(bytes)[..10];
            }
            else if (name.EndsWith(".liquid") && !name.StartsWith("partials/"))
            {
                if (Parser.TryParse(System.Text.Encoding.UTF8.GetString(bytes), out var template, out var error))
                {
                    theme._templates[name] = template;
                }
                else
                {
                    problems.Add($"theme/{name}: {error}");
                }
            }
        }

        return theme;
    }

    /// <summary>The page layout.</summary>
    public IFluidTemplate Layout => _templates.GetValueOrDefault("layouts/base.html.liquid") ?? Defaults["base.html.liquid"];

    /// <summary>The template for a type in a format, or the one that lists every field.</summary>
    public IFluidTemplate For(string type, string format) =>
        _templates.GetValueOrDefault($"types/{type}.{format}.liquid") ?? Defaults[$"default.{format}.liquid"];

    private static FluidParser CreateParser()
    {
        var parser = new FluidParser();
        // {% edit "title" %} marks an element as clickable in the editor and prints nothing on the public site.
        parser.RegisterExpressionTag("edit", async (expression, output, _, context) =>
        {
            if (context.AmbientValues.ContainsKey("preview"))
            {
                var field = (await expression.EvaluateAsync(context)).ToStringValue(context);
                output.Write($" data-cms-field=\"{System.Net.WebUtility.HtmlEncode(field)}\"");
            }

            return Completion.Normal;
        });
        return parser;
    }

    private static Dictionary<string, IFluidTemplate> LoadDefaults()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetManifestResourceNames().Where(n => n.StartsWith("defaults/")).ToDictionary(n => n[9..], n =>
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(n)!);
            return Parser.Parse(reader.ReadToEnd());
        });
    }
}

/// <summary>Text that is already in the output format and must not be escaped again.</summary>
public sealed record Raw(string Text);
