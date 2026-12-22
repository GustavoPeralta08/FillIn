using FillIn.Testing;

namespace FillIn.Modules.Identity.Tests;

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<FillInApiFactory>
{
    public const string Name = "api";
}
