using FillIn.Testing;

namespace FillIn.Modules.Bookings.Tests;

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<FillInApiFactory>
{
    public const string Name = "api";
}
