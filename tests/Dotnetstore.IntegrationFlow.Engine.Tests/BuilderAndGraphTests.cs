using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.Engine.Tests;

public class BuilderAndGraphTests
{
    private readonly IIntegrationEnvironmentBuilder _builder = IntegrationEnvironment.CreateBuilder();

    private Task<IIntegrationEnvironment> BuildAsync() => _builder.BuildAsync(Test.Token);

    [Fact]
    public async Task Build_starts_nothing()
    {
        var resource = new FakeResource("a").Register(_builder);

        await using var environment = await BuildAsync();

        Assert.Equal(EnvironmentState.Created, environment.State);
        Assert.Equal(ResourceState.Created, resource.State);
        Assert.Equal(0, resource.StartCount);
    }

    [Fact]
    public async Task Duplicate_names_are_rejected_regardless_of_case()
    {
        new FakeResource("db").Register(_builder);
        new FakeResource("DB").Register(_builder);

        var error = await Assert.ThrowsAsync<ResourceGraphException>(BuildAsync);

        Assert.Contains("DB", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_dependency_is_rejected()
    {
        new FakeResource("api", "db").Register(_builder);

        var error = await Assert.ThrowsAsync<ResourceGraphException>(BuildAsync);

        Assert.Contains("'db'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cycle_is_reported_with_its_path()
    {
        new FakeResource("a", "b").Register(_builder);
        new FakeResource("b", "c").Register(_builder);
        new FakeResource("c", "a").Register(_builder);

        var error = await Assert.ThrowsAsync<ResourceGraphException>(BuildAsync);

        Assert.Equal("Circular dependency: a -> b -> c -> a.", error.Message);
    }

    [Fact]
    public async Task Self_dependency_is_a_cycle()
    {
        new FakeResource("a", "a").Register(_builder);

        var error = await Assert.ThrowsAsync<ResourceGraphException>(BuildAsync);

        Assert.Equal("Circular dependency: a -> a.", error.Message);
    }

    [Fact]
    public async Task Resource_must_use_its_registered_name()
    {
        _builder.AddResource("expected", _ => new FakeResource("other"));

        await Assert.ThrowsAsync<ResourceGraphException>(BuildAsync);
    }

    [Fact]
    public async Task Resources_can_be_resolved_by_type_and_name()
    {
        var first = new FakeResource("first").Register(_builder);
        var second = new FakeResource("second").Register(_builder);

        await using var environment = await BuildAsync();

        Assert.Equal(2, environment.Resources.Count);
        Assert.Same(second, environment.GetResource<FakeResource>("SECOND"));
        Assert.Same(first, environment.GetResource<FakeResource>("first"));
        var ambiguous = Assert.Throws<InvalidOperationException>(() => environment.GetResource<FakeResource>());
        Assert.Contains("first, second", ambiguous.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => environment.GetResource<FakeResource>("third"));
        Assert.Throws<InvalidOperationException>(() => environment.GetResource<IOtherHandle>());
        Assert.Throws<InvalidOperationException>(() => environment.GetResource<IOtherHandle>("first"));
    }

    [Fact]
    public async Task Only_declared_dependencies_are_accessible()
    {
        var database = new FakeResource("db").Register(_builder);
        new FakeResource("other").Register(_builder);
        var api = new FakeResource("api", "db").Register(_builder);

        await using var environment = await BuildAsync();

        Assert.Same(database, api.Context.GetDependency<FakeResource>("DB"));
        Assert.Throws<InvalidOperationException>(() => api.Context.GetDependency<FakeResource>("other"));
        Assert.Throws<InvalidOperationException>(() => api.Context.GetDependency<IOtherHandle>("db"));
    }

    [Fact]
    public async Task Dependencies_are_not_accessible_while_building()
    {
        _builder.AddResource("a", context =>
        {
            context.GetDependency<IResourceHandle>("b");
            return new FakeResource("a");
        });

        await Assert.ThrowsAsync<InvalidOperationException>(BuildAsync);
    }

    [Fact]
    public void Invalid_settings_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _builder.WithTimeout(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => _builder.WithShutdownTimeout(TimeSpan.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => _builder.WithStartupParallelism(0));
        Assert.Throws<ArgumentException>(() => _builder.AddResource(" ", _ => new FakeResource("a")));
    }

    private interface IOtherHandle : IResourceHandle;
}
