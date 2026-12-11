using System;
using System.IO;
using System.Linq;
using System.Text;
using Cake.Common;
using Cake.Common.Build;
using Cake.Common.Diagnostics;
using Cake.Common.IO;
using Cake.Common.Tools.DotNet;
using Cake.Common.Tools.DotNet.Build;
using Cake.Common.Tools.DotNet.MSBuild;
using Cake.Common.Tools.DotNet.Pack;
using Cake.Common.Tools.DotNet.Restore;
using Cake.Common.Tools.DotNet.Test;
using Cake.Common.Tools.DotNet.Tool;
using Cake.Common.Tools.GitVersion;
using Cake.Core;
using Cake.Core.Diagnostics;
using Cake.Core.IO;
using Cake.Frosting;

public static class Program
{
    public static int Main(string[] args)
    {
        // CI systems (e.g. AppVeyor) read the build output as UTF-8.
        // Without this, the output is written using the console code page, which scrambles non-ASCII characters (e.g. the task summary table).
        // On Windows this also switches the console code page, so child processes sharing the console write UTF-8, too.
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        return new CakeHost()
            .UseContext<BuildContext>()
            .UseLifetime<Lifetime>()
            .UseWorkingDirectory(FindRootDirectory())
            .InstallTool(new Uri("dotnet:?package=GitVersion.Tool&version=6.5.1"))
            .Run(TranslatePositionalTarget(args));
    }

    // Allows "build.cmd CI" (Nuke style) in addition to "build.cmd --target=CI".
    static string[] TranslatePositionalTarget(string[] args)
    {
        if (args.Length > 0
            && args[0].StartsWith('-') == false)
        {
            return ["--target=" + args[0], .. args[1..]];
        }

        return args;
    }

    static string FindRootDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
               && File.Exists(System.IO.Path.Combine(directory.FullName, "Fluent.Ribbon.sln")) == false)
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new Exception("Could not find repository root (Fluent.Ribbon.sln).");
    }
}

public class BuildContext : FrostingContext
{
    public BuildContext(ICakeContext context)
        : base(context)
    {
        IsLocalBuild = context.BuildSystem().IsLocalBuild;
        BuildConfiguration = context.Argument("configuration", IsLocalBuild ? "Debug" : "Release");

        RootDirectory = context.Environment.WorkingDirectory;
        ArtifactsDirectory = context.Argument("artifactsDirectory", RootDirectory.Combine("artifacts").FullPath);
    }

    public bool IsLocalBuild { get; }

    public string BuildConfiguration { get; }

    // Initialized in Lifetime.Setup, because tools (GitVersion) are only installed after the context was created.
    public GitVersion? GitVersion { get; set; }

    public string InformationalVersion => GitVersion?.InformationalVersion ?? "1.0.0";

    public string SemVer => GitVersion?.SemVer ?? "1.0.0";

    public string FullSemVer => GitVersion?.FullSemVer ?? "1.0.0";

    public string AssemblySemVer => GitVersion?.AssemblySemVer ?? "1.0.0";

    public string AssemblySemFileVer => GitVersion?.AssemblySemFileVer ?? "1.0.0";

    public string MajorMinorPatch => GitVersion?.MajorMinorPatch ?? "1.0.0";

    // Define directories.
    public DirectoryPath RootDirectory { get; }

    public FilePath SolutionFile => RootDirectory.CombineWithFilePath("Fluent.Ribbon.sln");

    public DirectoryPath FluentRibbonDirectory => RootDirectory.Combine("Fluent.Ribbon");

    public DirectoryPath BuildBinDirectory => RootDirectory.Combine("bin");

    public DirectoryPath ReferenceDataDir => RootDirectory.Combine("ReferenceData");

    public DirectoryPath ArtifactsDirectory { get; }

    public DirectoryPath TestResultsDir => RootDirectory.Combine("TestResults");
}

public sealed class Lifetime : FrostingLifetime<BuildContext>
{
    public override void Setup(BuildContext context, ISetupContext info)
    {
        try
        {
            context.GitVersion = context.GitVersion(new GitVersionSettings
            {
                NoFetch = true,
                OutputType = GitVersionOutput.Json
            });
        }
        catch (Exception exception) when (context.IsLocalBuild)
        {
            context.Warning("Could not initialize GitVersion: {0}", exception.Message);
        }

        if (context.GitVersion is null
            && context.IsLocalBuild == false)
        {
            throw new CakeException("Could not initialize GitVersion.");
        }

        context.Information("IsLocalBuild      : {0}", context.IsLocalBuild);
        context.Information("Configuration     : {0}", context.BuildConfiguration);

        context.Information("Informational     : {0}", context.InformationalVersion);
        context.Information("SemVer            : {0}", context.SemVer);
        context.Information("FullSemVer        : {0}", context.FullSemVer);
        context.Information("AssemblySemVer    : {0}", context.AssemblySemVer);
        context.Information("AssemblySemFileVer: {0}", context.AssemblySemFileVer);
        context.Information("MajorMinorPatch   : {0}", context.MajorMinorPatch);
    }

    public override void Teardown(BuildContext context, ITeardownContext info)
    {
    }
}

[TaskName("CleanOutput")]
public sealed class CleanOutputTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists(context.ArtifactsDirectory);
        context.CleanDirectory(context.ArtifactsDirectory);
    }
}

[TaskName("Restore")]
public sealed class RestoreTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.DotNetTool("tool", new DotNetToolSettings { ArgumentCustomization = args => args.Append("restore") });

        context.DotNetRestore(context.SolutionFile.FullPath, new DotNetRestoreSettings());
    }
}

[TaskName("XamlStyler")]
[IsDependentOn(typeof(RestoreTask))]
public sealed class XamlStylerTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.DotNetTool("xstyler", new DotNetToolSettings
        {
            ArgumentCustomization = args => args
                .Append("--recursive")
                .Append("--directory")
                .AppendQuoted(context.RootDirectory.FullPath)
        });
    }
}

[TaskName("Compile")]
[IsDependentOn(typeof(RestoreTask))]
[IsDependentOn(typeof(XamlStylerTask))]
public sealed class CompileTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.DotNetBuild(context.SolutionFile.FullPath, new DotNetBuildSettings
        {
            Configuration = context.BuildConfiguration,
            NoRestore = true,
            Verbosity = DotNetVerbosity.Minimal,
            MSBuildSettings = new DotNetMSBuildSettings()
                .SetAssemblyVersion(context.AssemblySemVer)
                .SetFileVersion(context.AssemblySemVer)
                .SetInformationalVersion(context.InformationalVersion)
        });
    }
}

[TaskName("Pack")]
[IsDependentOn(typeof(CleanOutputTask))]
[IsDependentOn(typeof(CompileTask))]
public sealed class PackTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        var msBuildSettings = new DotNetMSBuildSettings()
            .WithProperty("PackageOutputPath", context.ArtifactsDirectory.FullPath)
            .SetVersion(context.FullSemVer)
            .SetAssemblyVersion(context.AssemblySemVer)
            .SetFileVersion(context.AssemblySemFileVer)
            .SetInformationalVersion(context.InformationalVersion);

        if (context.GitVersion is not null)
        {
            msBuildSettings
                .WithProperty("RepositoryBranch", context.GitVersion.BranchName)
                .WithProperty("RepositoryCommit", context.GitVersion.Sha);
        }

        context.DotNetPack(context.FluentRibbonDirectory.CombineWithFilePath("Fluent.Ribbon.csproj").FullPath, new DotNetPackSettings
        {
            Configuration = context.BuildConfiguration,
            MSBuildSettings = msBuildSettings
        });

        context.Zip(context.BuildBinDirectory.Combine("Fluent.Ribbon").Combine(context.BuildConfiguration), context.ArtifactsDirectory.CombineWithFilePath($"Fluent.Ribbon-v{context.FullSemVer}.zip"));
        context.Zip(context.BuildBinDirectory.Combine("Fluent.Ribbon.Showcase").Combine(context.BuildConfiguration), context.ArtifactsDirectory.CombineWithFilePath($"Fluent.Ribbon.Showcase-v{context.FullSemVer}.zip"));
    }
}

// Does not depend on Compile (same as the former Nuke "After(Compile)"), so a full build must have run before.
[TaskName("Test")]
public sealed class TestTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists(context.TestResultsDir);
        context.CleanDirectory(context.TestResultsDir);

        context.DotNetTest(context.RootDirectory.CombineWithFilePath("Fluent.Ribbon.Tests/Fluent.Ribbon.Tests.csproj").FullPath, new DotNetTestSettings
        {
            Configuration = context.BuildConfiguration,
            NoBuild = true,
            NoRestore = true,
            Loggers = ["trx"],
            ResultsDirectory = context.TestResultsDir,
            Verbosity = DotNetVerbosity.Normal
        });
    }
}

[TaskName("ResourceKeys")]
public sealed class ResourceKeysTask : FrostingTask<BuildContext>
{
    public override void Run(BuildContext context)
    {
        var resourceKeys = new ResourceKeys(context.Log,
            context.FluentRibbonDirectory.CombineWithFilePath("Themes/Styles.xaml").FullPath,
            context.FluentRibbonDirectory.CombineWithFilePath("Themes/Themes/Theme.Template.xaml").FullPath);

        var vNextResourceKeys = resourceKeys.ElementsWithNonTypeKeys
            .Select(x => x.Key)
            .Distinct()
            .OrderBy(x => x)
            .ToList();

        context.Information($"Peeked keys  : {resourceKeys.PeekedKeys.Count}");
        context.Information($"Filtered keys: {resourceKeys.ElementsWithNonTypeKeys.Count}");
        context.Information($"Distinct keys: {vNextResourceKeys.Count}");

        if (resourceKeys.CheckKeys() is false)
        {
            throw new CakeException("Wrong resource keys found.");
        }

        File.WriteAllLines(context.ReferenceDataDir.CombineWithFilePath("vNextResourceKeys.txt").FullPath, vNextResourceKeys, Encoding.UTF8);

        var vCurrentResourceKeys = File.ReadAllLines(context.ReferenceDataDir.CombineWithFilePath("vCurrentResourceKeys.txt").FullPath, Encoding.UTF8);

        var removedKeys = vCurrentResourceKeys.Except(vNextResourceKeys);
        var addedKeys = vNextResourceKeys.Except(vCurrentResourceKeys);

        context.Information("|Old|New|");
        context.Information("|---|---|");

        foreach (var removedKey in removedKeys)
        {
            context.Information($"|{removedKey}|---|");
        }

        foreach (var addedKey in addedKeys)
        {
            context.Information($"|---|{addedKey}|");
        }
    }
}

[TaskName("CI")]
[IsDependentOn(typeof(CompileTask))]
[IsDependentOn(typeof(TestTask))]
[IsDependentOn(typeof(PackTask))]
public sealed class CITask : FrostingTask<BuildContext>
{
}

[TaskName("Default")]
[IsDependentOn(typeof(CompileTask))]
public sealed class DefaultTask : FrostingTask<BuildContext>
{
}
