using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// 从工程根目录运行，参数为本次 Player 编译的 Assembly-CSharp.rsp。
const string root = "Assets/GameClient/";
static int Layer(string file)
{
    if (!file.StartsWith(root, StringComparison.Ordinal)) return -1;
    return file[root.Length..].Split('/')[0] switch
    {
        "0_Framework" => 0, "1_GamePlay" => 1, "2_Presentation" => 2, "App" => 3, _ => -1
    };
}

static HashSet<string> Violations(CSharpCompilation project)
{
    var results = new HashSet<string>();
    foreach (var tree in project.SyntaxTrees)
    {
        int layer = Layer(tree.FilePath);
        if (layer < 0) continue;
        var model = project.GetSemanticModel(tree);
        foreach (var node in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var symbol = model.GetSymbolInfo(node).Symbol;
            if (symbol is IAliasSymbol alias) symbol = alias.Target;
            if (symbol == null) continue;
            var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
            string name = type?.OriginalDefinition.ToDisplayString() ?? symbol.ToDisplayString();
            int target = type == null ? -1 : type.OriginalDefinition.DeclaringSyntaxReferences
                .Select(r => Layer(r.SyntaxTree.FilePath)).DefaultIfEmpty(-1).Max();
            if (target <= layer && name != "UnityEditor" && !name.StartsWith("UnityEditor.")) continue;
            results.Add($"{tree.FilePath}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1} -> {name}");
        }
    }
    return results;
}

// 同名类型按实际绑定区分。分层内互引允许，跨层环必含至少一条反向边。
var sample = CSharpCompilation.Create("BoundarySample", new[]
{
    CSharpSyntaxTree.ParseText("namespace V { public class Entry {} }", path: root + "2_Presentation/View.cs"),
    CSharpSyntaxTree.ParseText("namespace M { class Entry {} class OK { Entry value; } }", path: root + "1_GamePlay/OK.cs"),
    CSharpSyntaxTree.ParseText("class Bad { V.Entry value; }", path: root + "1_GamePlay/Bad.cs")
}, new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
if (!Violations(sample).Single().Contains("Bad.cs")) throw new InvalidDataException("同名类型测试失败");

var lines = File.ReadAllLines(args.Single());
string[] Values(string prefix) => lines.Where(s => s.StartsWith(prefix)).Select(s => s[prefix.Length..].Trim('"')).ToArray();
var defines = Values("-define:");
if (defines.Contains("UNITY_EDITOR")) throw new InvalidDataException("需要 Player 编译参数");
var options = new CSharpParseOptions(preprocessorSymbols: defines);
var files = lines.Select(s => s.Trim('"').Replace((char)92, '/')).Where(s =>
    s.EndsWith(".cs") && !s.Contains("/Shaders/lilToon/")).ToArray();
if (!files.Any(s => s.EndsWith("/OnlinePartyResources.cs"))) throw new InvalidDataException("请先更新 Player 构建");
// 验收注入脚本在构建后撤下，四层工程代码必须全部存在。
var trees = files.Where(f => Layer(f) >= 0 || File.Exists(f)).Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), options, f));
var project = CSharpCompilation.Create("PlayerCheck", trees,
    Values("-r:").Select(f => MetadataReference.CreateFromFile(Path.GetFullPath(f))),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
var errors = project.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
foreach (var error in errors.Take(10)) Console.WriteLine(error);
var issues = Violations(project);
foreach (var issue in issues.Order()) Console.WriteLine(issue);
Console.WriteLine($"同名正反例通过，四层源码 {files.Count(f => Layer(f) >= 0)}，绑定错误 {errors.Length}，违规 {issues.Count}");
return errors.Length + issues.Count == 0 ? 0 : 1;
