// A collection navigation that is the whole of a projection, Select(_ => _.Employees), is loaded the
// same way as one bound into it, so gets the default ordering of its entity.
// Department: DisplayOrder. Employee: HireDate descending.
public class ProjectedNavigationTests
{
    public static IEnumerable<Func<(string Name, Func<TestDbContext, Task<List<Employee>>> Query, string[] Expected)>> Navigations()
    {
        yield return () => ("First", _ => _.Departments.Select(_ => _.Employees).FirstAsync(), ["Bob", "Alice", "Charlie"]);
        yield return () => ("TakeThenSingle", _ => _.Departments.Take(1).Select(_ => _.Employees).SingleAsync(), ["Bob", "Alice", "Charlie"]);
        yield return () => ("NoTrackingThenFirst", _ => _.Departments.Select(_ => _.Employees).AsNoTracking().FirstAsync(), ["Bob", "Alice", "Charlie"]);

        // A Single returns the collection as the one row of the query, so is not itself ordered
        yield return () => ("Single", _ => _.Departments.Where(_ => _.Name == "Engineering").Select(_ => _.Employees).SingleAsync(), ["Bob", "Alice", "Charlie"]);
        yield return () => ("SingleOrDefault", async _ => (await _.Departments.Where(_ => _.Name == "Sales").Select(_ => _.Employees).SingleOrDefaultAsync())!, ["Diana", "Eve"]);
        yield return () => ("SingleOfList", _ => _.Departments.Where(_ => _.Name == "Engineering").Select(_ => _.Employees.ToList()).SingleAsync(), ["Bob", "Alice", "Charlie"]);
        yield return () => ("SingleOfOrderedList", _ => _.Departments.Where(_ => _.Name == "Engineering").Select(_ => _.Employees.OrderBy(_ => _.Name).ToList()).SingleAsync(), ["Alice", "Bob", "Charlie"]);
        yield return () => ("SynchronousSingle", _ => Task.FromResult(_.Departments.Where(_ => _.Name == "Engineering").Select(_ => _.Employees).Single()), ["Bob", "Alice", "Charlie"]);
    }

    [Test]
    [MethodDataSource(nameof(Navigations))]
    public async Task Navigation((string Name, Func<TestDbContext, Task<List<Employee>>> Query, string[] Expected) navigation)
    {
        await using var database = await ModuleInitializer.SqlInstance.Build($"Navigation_{navigation.Name}");
        await using var context = NewStrictContext(database);

        var result = await navigation.Query(context);

        await Assert.That(result.Select(_ => _.Name)).IsEquivalentTo(navigation.Expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task EveryRow_AppliesDefaultOrder()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = NewStrictContext(database);

        var results = await context.Departments
            .Select(_ => _.Employees)
            .ToListAsync();

        await Assert.That(results.SelectMany(_ => _).Select(_ => _.Name)).IsEquivalentTo(["Bob", "Alice", "Charlie", "Diana", "Eve", "Frank"], CollectionOrdering.Matching);
    }

    // The projection is not the result, so the navigation is left as the operator after it was
    // given it
    [Test]
    public async Task NavigationThatIsComposedOver_IsLeftAlone()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = NewStrictContext(database);

        var results = await context.Departments
            .Select(_ => _.Employees)
            .SelectMany(_ => _)
            .Select(_ => _.Name)
            .ToListAsync();

        // The rows are employees, so are in the default order of an employee
        await Assert.That(results).IsEquivalentTo(["Frank", "Bob", "Diana", "Alice", "Eve", "Charlie"], CollectionOrdering.Matching);
    }

    // An ordering that does nothing can be set to throw
    static TestDbContext NewStrictContext(SqlDatabase<TestDbContext> database)
    {
        var builder = new DbContextOptionsBuilder<TestDbContext>();
        builder.UseSqlServer(database.ConnectionString);
        builder.UseDefaultOrderBy();
        builder.ThrowOnAntiPatterns(_ => _.ThrowOnDiscardedOrderBy = true);
        return new(builder.Options);
    }
}
