using Docfx;
using Docfx.Common;
using Docfx.Dotnet;

const string config = "docfx.json";
Logger.WarningsAsErrors = true;
await DotnetApiCatalog.GenerateManagedReferenceYamlFiles(config);
await Docset.Build(config);
return Logger.HasError || Logger.WarningCount > 0 ? 1 : 0;
