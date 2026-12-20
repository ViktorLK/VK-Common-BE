using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Persist;

namespace VK.Tools.SourceGenerators.UnitTests.Persist;

public sealed class VKPersistMapperGeneratorTests
{
    private const string PersistStubs = """
using System;
using System.Collections.Generic;

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKPersistEntityAttribute : Attribute
    {
        public VKPersistEntityAttribute(Type domainType) => DomainType = domainType;
        public Type DomainType { get; }
        public string[] FlattenBy { get; set; } = Array.Empty<string>();
        public string[] ProjectBy { get; set; } = Array.Empty<string>();
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistKeyAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistIgnoreAttribute : Attribute { }

    public static class VKGuard
    {
        public static T NotNull<T>(T value) => value;
    }
}
""";

    [Fact]
    public void Generate_ValidSimpleEntity_EmitsMapperAndCompilesCleanly()
    {
        const string source = PersistStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using VK.Blocks.Core;
    public sealed class Order
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    [VKPersistEntity(typeof(Order))]
    public sealed class OrderEntity
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: null,
            new VKPersistMapperGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("ToDomain");
        generated.Should().Contain("ToEntity");
        generated.Should().Contain("MapOnto");
    }

    [Fact]
    public void Generate_ValidFlattenByAndProjectBy_EmitsFlatteningAndThreePhaseSyncAndCompilesCleanly()
    {
        const string source = PersistStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using System.Collections.Generic;
    using VK.Blocks.Core;

    public sealed class ShippingAddress
    {
        public string City { get; set; } = string.Empty;
        public string PostalCode { get; set; } = string.Empty;
    }

    public sealed class InvoiceLine
    {
        [VKPersistKey]
        public Guid LineId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public int Quantity { get; set; }
    }

    public sealed class Invoice
    {
        public Guid Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public ShippingAddress Address { get; set; } = new();
        public IReadOnlyList<InvoiceLine> Lines { get; set; } = Array.Empty<InvoiceLine>();
    }

    public sealed class InvoiceLineEntity
    {
        public Guid InvoiceId { get; set; }
        [VKPersistKey]
        public Guid LineId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public int Quantity { get; set; }
    }

    [VKPersistEntity(typeof(Invoice), FlattenBy = new[] { "Address" }, ProjectBy = new[] { "Lines" })]
    public sealed class InvoiceEntity
    {
        public Guid Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string PostalCode { get; set; } = string.Empty;
        public List<InvoiceLineEntity> Lines { get; set; } = new();
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: null,
            new VKPersistMapperGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("City = ");
        generated.Should().Contain("PostalCode = ");
        generated.Should().Contain("InvoiceId");
        generated.Should().Contain("MapOnto");
    }

    [Fact]
    public void Generate_FlattenByMissingPropertyOnEntity_ReportsVK2013()
    {
        const string source = PersistStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using VK.Blocks.Core;
    public sealed class Address
    {
        public string City { get; set; } = string.Empty;
        public string ZipCode { get; set; } = string.Empty;
    }

    public sealed class Customer
    {
        public Guid Id { get; set; }
        public Address HomeAddress { get; set; } = new();
    }

    [VKPersistEntity(typeof(Customer), FlattenBy = new[] { "HomeAddress" })]
    public sealed class CustomerEntity
    {
        public Guid Id { get; set; }
        public string City { get; set; } = string.Empty;
        // Missing ZipCode column
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKPersistMapperGenerator(),
            assemblyName: "VK.Blocks.Sample");

        runResult.Diagnostics.Should().Contain(d => d.Id == "VK2013" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generate_FlattenByNestedComplexType_ReportsVK2010()
    {
        const string source = PersistStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using System.Collections.Generic;
    using VK.Blocks.Core;
    public sealed class Tag
    {
        public string Label { get; set; } = string.Empty;
    }

    public sealed class Profile
    {
        public List<Tag> Tags { get; set; } = new();
    }

    public sealed class User
    {
        public Guid Id { get; set; }
        public Profile Profile { get; set; } = new();
    }

    [VKPersistEntity(typeof(User), FlattenBy = new[] { "Profile" })]
    public sealed class UserEntity
    {
        public Guid Id { get; set; }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKPersistMapperGenerator(),
            assemblyName: "VK.Blocks.Sample");

        runResult.Diagnostics.Should().Contain(d => d.Id == "VK2010" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generate_ProjectByChildMissingFkAndKey_ReportsVK2011AndVK2012()
    {
        const string source = PersistStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using System.Collections.Generic;
    using VK.Blocks.Core;
    public sealed class OrderItem
    {
        public string Sku { get; set; } = string.Empty;
    }

    public sealed class Order
    {
        public Guid Id { get; set; }
        public List<OrderItem> Items { get; set; } = new();
    }

    public sealed class OrderItemEntity
    {
        public string Sku { get; set; } = string.Empty;
    }

    [VKPersistEntity(typeof(Order), ProjectBy = new[] { "Items" })]
    public sealed class OrderEntity
    {
        public Guid Id { get; set; }
        public List<OrderItemEntity> Items { get; set; } = new();
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKPersistMapperGenerator(),
            assemblyName: "VK.Blocks.Sample");

        runResult.Diagnostics.Should().Contain(d => d.Id == "VK2011" && d.Severity == DiagnosticSeverity.Error);
        runResult.Diagnostics.Should().Contain(d => d.Id == "VK2012" && d.Severity == DiagnosticSeverity.Error);
    }
}
