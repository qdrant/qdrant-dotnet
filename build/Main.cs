using System.CommandLine;
using System.CommandLine.Invocation;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Bullseye;
using SharpCompress.Common;
using SharpCompress.Readers;
using static BuildTargets;
using static Bullseye.Targets;
using static SimpleExec.Command;

const string packOutput = "nuget";
const string protosDir = "protos";
const string project = "Qdrant.Client";
const string serverlessProto = "src/Qdrant.Client/Serverless/serverless_collections.proto";

var doc = XDocument.Load("Directory.Build.props");
var qdrantVersion = doc.Descendants(XName.Get("QdrantVersion", "http://schemas.microsoft.com/developer/msbuild/2003"))
	.First().Value;

var overwriteProtosOption = new Option<bool>(
	["--overwrite-protos", "-o"],
	() => false,
	"Overwrite already downloaded Proto files."
);

var cmd = new RootCommand
{
	new Argument<string[]>("targets")
	{
		Description =
			"A list of targets to run or list. If not specified, the \"default\" target will be run, or all targets will be listed.",
	},
	overwriteProtosOption
};

foreach (var (aliases, description) in Options.Definitions)
	cmd.Add(new Option<bool>(aliases.ToArray(), description));

cmd.SetHandler(async (InvocationContext context) =>
{
	// translate from System.CommandLine to Bullseye
	var cmdLine = cmd.Parse(args);
	var targets = cmdLine.CommandResult.Tokens.Select(token => token.Value);
	var overwriteProtos = context.ParseResult.GetValueForOption(overwriteProtosOption);
	var options = new Options(Options.Definitions.Select(d => (d.Aliases[0],
		cmdLine.GetValueForOption(cmd.Options.OfType<Option<bool>>().Single(o => o.HasAlias(d.Aliases[0]))))));

	Target(Restore, () =>
	{
		Run("dotnet", "restore");
		Run("dotnet", "tool restore");
	});

	Target(CleanBuildOutput, [Restore], () =>
	{
		Run("dotnet", "clean -c Release -v m --nologo");
	});

	Target(DownloadProtos, async () =>
	{
		var protosTagDir = Path.Combine(protosDir, qdrantVersion);
		if (Directory.Exists(protosTagDir) && Directory.EnumerateFileSystemEntries(protosTagDir).Any())
		{
			if (!overwriteProtos)
			{
				Console.WriteLine($"Already downloaded protos for {qdrantVersion}");
				return;
			}
			else
			{
				Console.WriteLine($"Overwriting existing protos for {qdrantVersion}");
				Directory.Delete(protosTagDir, true);
			}
		}

		Directory.CreateDirectory(protosTagDir);
		Console.WriteLine($"Downloading protos for tag {qdrantVersion} to {protosTagDir}");
		var url = $"https://api.github.com/repos/qdrant/qdrant/tarball/{qdrantVersion}";
		var protoFileRegex = new Regex(".*?lib/api/src/grpc/proto/.*?.proto");
		var privateProtoFileRegex = new Regex("(?:.*?internal.*?|raft_service|health_check|shard_snapshots_service|indexing_service|indexing_task_service|storage_read_service).proto");
		var client = new HttpClient
		{
			DefaultRequestHeaders = { UserAgent = { new ProductInfoHeaderValue("qdrant-dotnet", "1.0.0") } },
		};

		var response = await client.GetAsync(url);
		await using var stream = await response.Content.ReadAsStreamAsync();
		using var reader = ReaderFactory.OpenReader(stream);
		while (reader.MoveToNextEntry())
		{
			var entry = reader.Entry;
			if (!entry.IsDirectory && protoFileRegex.IsMatch(entry.Key!) && !privateProtoFileRegex.IsMatch(entry.Key!))
				reader.WriteEntryToDirectory(protosTagDir, new ExtractionOptions { ExtractFullPath = false, Overwrite = true });
		}

		{
			// remove references to private proto files from qdrant.proto, to allow protogen to work
			var file = $"{protosTagDir}/qdrant.proto";
			var contents = File.ReadAllLines(file).ToList();
			for (var i = contents.Count - 1; i >= 0; i--)
			{
				var line = contents[i];
				if (line.StartsWith("import") && privateProtoFileRegex.IsMatch(line))
					contents.RemoveAt(i);
			}
			File.WriteAllLines(file, contents);
		}
	});

	Target(SyncServerlessProto, async () =>
	{
		const string url =
			"https://raw.githubusercontent.com/qdrant/qdrant-cloud-public-api/main/proto/qdrant/serverless/collections.proto";
		const string header =
			"""
			// Source: https://github.com/qdrant/qdrant-cloud-public-api/blob/main/proto/qdrant/serverless/collections.proto
			// Renamed because the protobuf registry already has the regular qdrant "collections.proto".
			// buf.validate options are stripped: they are server-side only.
			// Regenerate with: ./build.sh sync-serverless-proto

			""";

		using var client = new HttpClient();
		var proto = await client.GetStringAsync(url);

		// buf.validate is server-side only and would need an extra proto dependency. Only plain
		// single-option lists and brace-delimited message options are stripped. Anything else is
		// left in place and fails the check.
		const string csharpNamespace = "option csharp_namespace = \"Qdrant.Client.Grpc.Serverless\";";
		proto = proto.Replace("import \"buf/validate/validate.proto\";\n", "");
		proto = Regex.Replace(proto, @"\s*\[\(buf\.validate\.[^\[\]""',]*\]", "");
		proto = Regex.Replace(proto, @"\n[ \t]*option \(buf\.validate\.[\w.]+\)[\w.]* = \{[^{}]*\};", "");
		proto = proto.Replace("package qdrant.serverless;\n", $"package qdrant.serverless;\n\n{csharpNamespace}\n");
		if (proto.Contains("buf.validate") || proto.Contains("buf/validate") || !proto.Contains(csharpNamespace))
			throw new InvalidOperationException("unexpected serverless proto, update sync-serverless-proto");

		await File.WriteAllTextAsync(serverlessProto, header + "\n" + proto);
		Console.WriteLine($"Synced {serverlessProto}");
	});

	Target(Format, [Restore], () =>
	{
		Run("dotnet", "format");
	});

	Target(Build, [DownloadProtos, CleanBuildOutput, Format], () =>
	{
		Run("dotnet", "build -c Release --nologo");
	});

	Target(Test, [Build], () =>
	{
		Run("dotnet", "test -c Release --no-build");
	});

	Target(CleanPackOutput, () =>
	{
		if (Directory.Exists(packOutput))
			Directory.Delete(packOutput, true);
	});

	Target(Pack, [Build, CleanPackOutput], () =>
	{
		var outputDir = Directory.CreateDirectory(packOutput);
		Run("dotnet",
			$"pack src/{project}/{project}.csproj -c Release -o \"{outputDir.FullName}\" --no-build --nologo");
	});

	Target(Default, [Test]);

	await RunTargetsAndExitAsync(targets, options, messageOnly: ex => ex is SimpleExec.ExitCodeException);
});

return await cmd.InvokeAsync(args);

internal static class BuildTargets
{
	public const string CleanBuildOutput = "clean-build-output";
	public const string CleanPackOutput = "clean-pack-output";
	public const string Build = "build";
	public const string Test = "test";
	public const string Default = "default";
	public const string Restore = "restore";
	public const string Format = "format";
	public const string Pack = "pack";
	public const string DownloadProtos = "download-protos";
	public const string SyncServerlessProto = "sync-serverless-proto";
}
