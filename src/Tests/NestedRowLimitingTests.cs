// The shape of each query is what is being tested
// ReSharper disable ReplaceWithSingleCallToFirst
// ReSharper disable EntityFramework.UnsupportedServerSideFunctionCall

using Names = System.Linq.IQueryable<string>;

// A row limit has to be ordered wherever it is in a query, since which rows it chooses depends on it
public class NestedRowLimitingTests
{
    // Employees in default order of HireDate descending:
    // Frank (HR), Bob (Engineering), Diana (Sales), Alice (Engineering), Eve (Sales), Charlie (Engineering)
    // Employees in key order:
    // Alice, Bob, Charlie, Diana, Eve, Frank
    // Tasks in default order of Priority ascending:
    // Alice: Code review, Testing, Design
    // Bob: Monitor, Deploy
    // Tasks in key order:
    // Alice: Design, Code review, Testing
    // Bob: Deploy, Monitor

    public static IEnumerable<Func<(string Name, Func<TestDbContext, Names> Query, string[] Expected)>> Limits()
    {
        // An explicit ordering after the limit
        yield return () => ("TakeThenOrderBy", _ => _.Employees.Take(3).OrderBy(_ => _.Name).Select(_ => _.Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("SkipThenOrderBy", _ => _.Employees.Skip(3).OrderBy(_ => _.Name).Select(_ => _.Name), ["Alice", "Charlie", "Eve"]);
        yield return () => ("SkipTakeThenOrderBy", _ => _.Employees.Skip(1).Take(2).OrderByDescending(_ => _.Name).Select(_ => _.Name), ["Diana", "Bob"]);
        yield return () => ("WhereThenTakeThenOrderBy", _ => _.Employees.Where(_ => _.Name != "Bob").Take(2).OrderBy(_ => _.Name).Select(_ => _.Name), ["Diana", "Frank"]);
        yield return () => ("TakeThenWhereThenOrderBy", _ => _.Employees.Take(3).Where(_ => _.Name != "Bob").OrderBy(_ => _.Name).Select(_ => _.Name), ["Diana", "Frank"]);
        yield return () => ("TakeThenOrderByThenTake", _ => _.Employees.Take(3).OrderBy(_ => _.Name).Take(2).Select(_ => _.Name), ["Bob", "Diana"]);
        yield return () => ("TakeThenOrder", _ => _.Employees.Take(3).Order().Select(_ => _.Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("SelectThenTakeThenOrderBy", _ => _.Employees.Select(_ => _.Name).Take(3).OrderBy(_ => _), ["Bob", "Diana", "Frank"]);
        yield return () => ("ReverseThenTakeThenOrderBy", _ => _.Employees.Reverse().Take(2).OrderBy(_ => _.Name).Select(_ => _.Name), ["Charlie", "Eve"]);
        yield return () => ("TakeThenIncludeThenOrderBy", _ => _.Employees.Take(3).Include(_ => _.Department).OrderBy(_ => _.Name).Select(_ => _.Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("TakeThenJoinThenOrderBy", _ => _.Employees.Take(2).Join(_.Departments, _ => _.DepartmentId, _ => _.Id, (employee, department) => employee).OrderBy(_ => _.Name).Select(_ => _.Name), ["Bob", "Frank"]);
        yield return () => ("TakeThenSelectManyThenOrderBy", _ => _.Departments.Where(_ => _.Name != "Engineering").Take(1).SelectMany(_ => _.Employees).OrderBy(_ => _.Name).Select(_ => _.Name), ["Diana", "Eve"]);

        // A limit of the rows that came of another limit
        yield return () => ("TakeThenSelectManyThenTake", _ => _.Departments.Take(1).SelectMany(_ => _.Employees).Take(1).Select(_ => _.Name), ["Bob"]);
        yield return () => ("TakeThenSelectManyThenTakeThenOrderBy", _ => _.Departments.Take(1).SelectMany(_ => _.Employees).Take(1).OrderBy(_ => _.Salary).Select(_ => _.Name), ["Bob"]);

        // An explicit ordering before the limit
        yield return () => ("OrderByThenTake", _ => _.Employees.OrderBy(_ => _.Name).Take(2).Select(_ => _.Name), ["Alice", "Bob"]);
        yield return () => ("OrderThenTake", _ => _.Employees.Order().Take(2).Select(_ => _.Name), ["Alice", "Bob"]);
        yield return () => ("OrderDescendingThenTake", _ => _.Employees.OrderDescending().Take(2).Select(_ => _.Name), ["Frank", "Eve"]);
        yield return () => ("OrderByThenTakeThenTake", _ => _.Employees.OrderBy(_ => _.Name).Take(3).Take(1).Select(_ => _.Name), ["Alice"]);
        yield return () => ("OrderByThenSelectManyThenTake", _ => _.Departments.OrderBy(_ => _.Name).SelectMany(_ => _.Employees).Select(_ => _.Name).Take(3).OrderBy(_ => _), ["Alice", "Bob", "Charlie"]);

        // The second query of a set operation or a join
        yield return () => ("Union", _ => _.Employees.Where(_ => _.Name == "Eve").Union(_.Employees.Take(1)).OrderBy(_ => _.Name).Select(_ => _.Name), ["Eve", "Frank"]);
        yield return () => ("Concat", _ => _.Employees.Where(_ => _.Name == "Eve").Concat(_.Employees.Take(1)).OrderBy(_ => _.Name).Select(_ => _.Name), ["Eve", "Frank"]);
        yield return () => ("Except", _ => _.Employees.Except(_.Employees.Take(3)).OrderBy(_ => _.Name).Select(_ => _.Name), ["Alice", "Charlie", "Eve"]);
        yield return () => ("Intersect", _ => _.Employees.Intersect(_.Employees.Take(3)).OrderBy(_ => _.Name).Select(_ => _.Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("Join", _ => _.Departments.Join(_.Employees.Take(1), _ => _.Id, _ => _.DepartmentId, (department, employee) => employee.Name), ["Frank"]);
        yield return () => ("UnionOfNames", _ => _.Employees.Where(_ => _.Name == "Eve").Select(_ => _.Name).Union(_.Employees.Select(_ => _.Name).Take(1)).OrderBy(_ => _), ["Eve", "Frank"]);

        // A lambda
        yield return () => ("First", _ => _.Departments.Where(_ => _.Employees.First().Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("FirstOrDefault", _ => _.Departments.Where(_ => _.Employees.FirstOrDefault()!.Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("FirstWithPredicate", _ => _.Departments.Where(_ => _.Employees.First(_ => _.Name != "Bob").Name == "Alice" && _.Employees.First(_ => _.Name != "Alice").Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("Last", _ => _.Departments.Where(_ => _.Employees.Last().Name == "Charlie").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("ElementAt", _ => _.Departments.Where(_ => _.Employees.ElementAt(1).Name == "Alice").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("Take", _ => _.Departments.Where(_ => _.Employees.Take(1).Any(_ => _.Name == "Bob")).Select(_ => _.Name), ["Engineering"]);
        yield return () => ("Skip", _ => _.Departments.Where(_ => _.Employees.Skip(1).Any(_ => _.Name == "Alice")).Select(_ => _.Name), ["Engineering"]);
        yield return () => ("WhereThenFirst", _ => _.Departments.Where(_ => _.Employees.Where(_ => _.Name != "Charlie").First().Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("SelectThenFirst", _ => _.Departments.Where(_ => _.Employees.Select(_ => _.Name).First() == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("SelectThenWhereThenFirst", _ => _.Departments.Where(_ => _.Employees.Select(_ => new {_.Name}).Where(_ => _.Name != "Charlie").First().Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("TakeThenOrderByThenFirst", _ => _.Departments.Where(_ => _.Employees.Take(2).OrderByDescending(_ => _.Name).First().Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("ReverseThenFirst", _ => _.Departments.Where(_ => Enumerable.Reverse(_.Employees).First().Name == "Charlie").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("OfNavigation", _ => _.Departments.Where(_ => _.Employees.First().Tasks.First().Title == "Monitor").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("OfReference", _ => _.EmployeeTasks.Where(_ => _.Employee.Department.Employees.First().Name == "Bob" && _.Title == "Deploy").Select(_ => _.Title), ["Deploy"]);
        yield return () => ("AsQueryable", _ => _.Departments.Where(_ => _.Employees.AsQueryable().First().Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("Property", _ => _.Departments.Where(_ => EF.Property<List<Employee>>(_, "Employees").First().Name == "Bob").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("Query", data => data.Departments.Where(_ => data.Employees.First().DepartmentId == _.Id).Select(_ => _.Name), ["HR"]);
        yield return () => ("QueryContains", data => data.Employees.Where(_ => data.Employees.Take(3).Contains(_)).Select(_ => _.Name), ["Frank", "Bob", "Diana"]);
        yield return () => ("SelectThenWhereThenQueryContains", data => data.Employees.Where(_ => data.Employees.Select(_ => new {_.Id, _.Name}).Where(_ => _.Name != "Bob").Take(1).Any(x => x.Id == _.Id)).Select(_ => _.Name), ["Frank"]);
        yield return () => ("CapturedQuery", Captured, ["Frank", "Bob"]);
        yield return () => ("OrderByLambda", _ => _.Employees.Where(_ => _.Tasks.Count > 0).OrderBy(_ => _.Tasks.First().Title).Select(_ => _.Name), ["Alice", "Bob"]);
        yield return () => ("ThenByLambda", _ => _.Employees.Where(_ => _.Tasks.Count > 0).OrderBy(_ => 1 + _.Salary / 1000000).ThenBy(_ => _.Tasks.First().Title).Select(_ => _.Name), ["Alice", "Bob"]);
        yield return () => ("SelectManyLambda", _ => _.Departments.SelectMany(_ => _.Employees.Take(1)).Select(_ => _.Name).OrderBy(_ => _), ["Bob", "Diana", "Frank"]);
        yield return () => ("SelectManyResult", _ => _.Departments.SelectMany(_ => _.Employees.Take(1), (department, employee) => employee.Name).OrderBy(_ => _), ["Bob", "Diana", "Frank"]);
        yield return () => ("GroupFirst", _ => _.Employees.GroupBy(_ => _.DepartmentId).Select(_ => _.First().Name).OrderBy(_ => _), ["Bob", "Diana", "Frank"]);
        yield return () => ("GroupFirstEntity", _ => _.Employees.GroupBy(_ => _.DepartmentId).Select(_ => _.First()).Select(_ => _.Name).OrderBy(_ => _), ["Bob", "Diana", "Frank"]);
        yield return () => ("GroupWhereFirst", _ => _.Employees.GroupBy(_ => _.DepartmentId).Select(_ => _.Where(_ => _.Name != "Charlie").First().Name).OrderBy(_ => _), ["Bob", "Diana", "Frank"]);
        yield return () => ("GroupSelectFirst", _ => _.Employees.GroupBy(_ => _.DepartmentId).Select(_ => _.Select(_ => _.Name).First()).OrderBy(_ => _), ["Bob", "Diana", "Frank"]);
        yield return () => ("SelectFirst", _ => _.Departments.Select(_ => _.Employees.First().Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("SelectTakeThenSingle", _ => _.Departments.Select(_ => _.Employees.Take(1).Single().Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("SelectTakeThenOrderByThenFirst", _ => _.Departments.Select(_ => _.Employees.Take(2).OrderBy(_ => _.Salary).First().Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("SelectSelectThenWhereThenFirst", _ => _.Departments.Select(_ => _.Employees.Select(_ => new {_.Name}).Where(_ => _.Name != "Charlie").First().Name), ["Bob", "Diana", "Frank"]);
        yield return () => ("SelectConditional", _ => _.Departments.Select(_ => _.DisplayOrder == 1 ? _.Employees.First().Name : "None").Where(_ => _ != "None"), ["Bob"]);

        // An explicit ordering of the limit is left as it is
        yield return () => ("OrderByThenFirst", _ => _.Departments.Where(_ => _.Employees.OrderBy(_ => _.Name).First().Name == "Alice").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("OrderThenFirst", _ => _.Departments.Where(_ => _.Employees.Order().First().Name == "Alice").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("OrderDescendingThenFirst", _ => _.Departments.Where(_ => _.Employees.OrderDescending().First().Name == "Charlie").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("GroupOrderByThenFirst", _ => _.Employees.GroupBy(_ => _.DepartmentId).Select(_ => _.OrderByDescending(_ => _.Name).First().Name).OrderBy(_ => _), ["Charlie", "Eve", "Frank"]);
        yield return () => ("SelectOrderDescending", _ => _.Departments.Select(_ => _.Employees.OrderDescending().First().Name), ["Charlie", "Eve", "Frank"]);
        yield return () => ("MaxBy", _ => _.Departments.Select(_ => _.Employees.MaxBy(_ => _.Salary)!.Name), ["Charlie", "Eve", "Frank"]);

        // A filtered projection, with an operator that only tags the query in between
        yield return () => ("SelectThenAsNoTrackingThenWhereThenTake", _ => _.Employees.Select(_ => new {_.Name}).AsNoTracking().Where(_ => _.Name != "Frank").Take(1).Select(_ => _.Name), ["Bob"]);
        yield return () => ("SelectThenTagWithThenWhereThenTake", _ => _.Employees.Select(_ => new {_.Name}).TagWith("tag").Where(_ => _.Name != "Frank").Take(1).Select(_ => _.Name), ["Bob"]);
        yield return () => ("SelectThenWhereThenAsNoTrackingThenTake", _ => _.Employees.Select(_ => new {_.Name}).Where(_ => _.Name != "Frank").AsNoTracking().Take(1).Select(_ => _.Name), ["Bob"]);

        // A join that projects, which is in the order of its first source
        yield return () => ("JoinThenTake", _ => _.Employees.Join(_.Departments, _ => _.DepartmentId, _ => _.Id, (employee, department) => new {Employee = employee.Name, Department = department.Name}).Take(2).Select(_ => _.Employee), ["Frank", "Bob"]);
        yield return () => ("JoinThenWhereThenTake", _ => _.Employees.Join(_.Departments, _ => _.DepartmentId, _ => _.Id, (employee, department) => new {Employee = employee.Name, Department = department.Name}).Where(_ => _.Department != "HR").Take(2).Select(_ => _.Employee), ["Bob", "Diana"]);
        yield return () => ("LeftJoinThenTake", _ => _.Employees.LeftJoin(_.Departments, _ => _.DepartmentId, _ => _.Id, (employee, department) => new {Employee = employee.Name}).Take(2).Select(_ => _.Employee), ["Frank", "Bob"]);
        yield return () => ("SelectManyResultThenTake", _ => _.Employees.SelectMany(_ => _.Tasks, (employee, task) => new {employee.Name, task.Title}).Take(2).Select(_ => _.Name), ["Bob", "Bob"]);
        yield return () => ("QuerySyntaxJoinThenTake", QuerySyntaxJoin, ["Frank", "Bob"]);

        // A filter of a Reverse, which the ordering has to go beneath
        yield return () => ("ReverseThenWhere", _ => _.Employees.Reverse().Where(_ => _.Name != "Charlie").Select(_ => _.Name), ["Eve", "Alice", "Diana", "Bob", "Frank"]);
        yield return () => ("ReverseThenWhereThenTake", _ => _.Employees.Reverse().Where(_ => _.Name != "Charlie").Take(2).Select(_ => _.Name), ["Eve", "Alice"]);
        yield return () => ("ReverseThenSelectThenWhere", _ => _.Employees.Reverse().Select(_ => _.Name).Where(_ => _ != "Charlie"), ["Eve", "Alice", "Diana", "Bob", "Frank"]);
        yield return () => ("ReverseThenWhereThenFirst", _ => _.Departments.Where(_ => Enumerable.Reverse(_.Employees).Where(_ => _.Name != "Charlie").First().Name == "Alice").Select(_ => _.Name), ["Engineering"]);

        // A First that is filtered to a key has the one row to choose from. One that is then joined
        // to more rows does not.
        yield return () => ("KeyThenFirst", _ => _.Departments.Where(_ => _.Employees.First(_ => _.Id == 3).Name == "Charlie").Select(_ => _.Name), ["Engineering"]);
        yield return () => ("KeyThenSelectManyThenFirst", _ => _.Departments.Where(_ => _.Employees.Where(_ => _.Id == 1).SelectMany(_ => _.Tasks).First().Title == "Code review").Select(_ => _.Name), ["Engineering"]);

        // An entity with no default ordering, and something that is not an entity
        yield return () => ("NoDefaultOrdering", data => data.EntitiesWithoutDefaultOrder.Where(_ => data.EntitiesWithoutDefaultOrder.OrderBy(_ => _.Value).Take(1).Contains(_)).Select(_ => _.Value), ["First"]);
        yield return () => ("Text", _ => _.Employees.Where(_ => _.Name.FirstOrDefault() == 'E').Select(_ => _.Name), ["Eve"]);
    }

    static Names Captured(TestDbContext data)
    {
        var employees = data.Employees.Take(2);
        return data.Employees.Where(_ => employees.Contains(_)).Select(_ => _.Name);
    }

    // The where comes between the join and the projection of it
    static Names QuerySyntaxJoin(TestDbContext data) =>
        (from employee in data.Employees
            join department in data.Departments on employee.DepartmentId equals department.Id
            where department.Name != "Sales"
            select employee.Name)
        .Take(2);

    [Test]
    [MethodDataSource(nameof(Limits))]
    public async Task Limit((string Name, Func<TestDbContext, Names> Query, string[] Expected) limit)
    {
        await using var database = await ModuleInitializer.SqlInstance.Build($"Limit_{limit.Name}");
        await using var context = database.NewDbContext();

        var result = await limit.Query(context).ToListAsync();

        await Assert.That(result).IsEquivalentTo(limit.Expected, CollectionOrdering.Matching);
    }

    // An ordering that does nothing can be set to throw
    [Test]
    [MethodDataSource(nameof(Limits))]
    public async Task NothingIsDiscarded((string Name, Func<TestDbContext, Names> Query, string[] Expected) limit)
    {
        await using var database = await ModuleInitializer.SqlInstance.Build($"NothingIsDiscarded_{limit.Name}");
        await using var context = NewStrictContext(database);

        var result = await limit.Query(context).ToListAsync();

        await Assert.That(result).IsEquivalentTo(limit.Expected, CollectionOrdering.Matching);
    }

    static TestDbContext NewStrictContext(SqlDatabase<TestDbContext> database)
    {
        var builder = new DbContextOptionsBuilder<TestDbContext>();
        builder.UseSqlServer(database.ConnectionString);
        builder.UseDefaultOrderBy();
        builder.ThrowOnAntiPatterns(_ => _.ThrowOnDiscardedOrderBy = true);
        return new(builder.Options);
    }

    public static IEnumerable<Func<(string Name, Func<TestDbContext, IQueryable<Department>> Query, string[] Expected)>> Includes()
    {
        yield return () => ("Take", _ => _.Departments.Include(_ => _.Employees.Take(2)), ["Bob", "Alice", "Diana", "Eve", "Frank"]);
        yield return () => ("TakeOne", _ => _.Departments.Include(_ => _.Employees.Take(1)), ["Bob", "Diana", "Frank"]);
        yield return () => ("Skip", _ => _.Departments.Include(_ => _.Employees.Skip(1)), ["Alice", "Charlie", "Eve"]);
        yield return () => ("SkipTake", _ => _.Departments.Include(_ => _.Employees.Skip(1).Take(1)), ["Alice", "Eve"]);
        yield return () => ("WhereThenTake", _ => _.Departments.Include(_ => _.Employees.Where(_ => _.Name != "Diana").Take(1)), ["Bob", "Eve", "Frank"]);
        yield return () => ("TakeThenWhere", _ => _.Departments.Include(_ => _.Employees.Take(1).Where(_ => _.Name != "Diana")), ["Bob", "Frank"]);
        yield return () => ("TakeThenOrderBy", _ => _.Departments.Include(_ => _.Employees.Skip(1).OrderBy(_ => _.Salary)), ["Alice", "Charlie", "Eve"]);
        yield return () => ("OrderByThenTake", _ => _.Departments.Include(_ => _.Employees.OrderBy(_ => _.Name).Take(1)), ["Alice", "Diana", "Frank"]);
        yield return () => ("Split", _ => _.Departments.Include(_ => _.Employees.Skip(1)).AsSplitQuery(), ["Alice", "Charlie", "Eve"]);
        yield return () => ("NoTracking", _ => _.Departments.Include(_ => _.Employees.Skip(1)).AsNoTracking(), ["Alice", "Charlie", "Eve"]);
        yield return () => ("AfterTake", _ => _.Departments.Take(2).Include(_ => _.Employees.Take(1)), ["Bob", "Diana"]);
        yield return () => ("ExplicitOrdering", _ => _.Departments.OrderByDescending(_ => _.DisplayOrder).Include(_ => _.Employees.Take(1)), ["Frank", "Diana", "Bob"]);
        yield return () => ("TakeThenExplicitOrdering", _ => _.Departments.Take(2).OrderByDescending(_ => _.DisplayOrder).Include(_ => _.Employees.Take(1)), ["Diana", "Bob"]);
        yield return () => ("ThenIncludeAfterTake", _ => _.Departments.Include(_ => _.Employees.Take(1)).ThenInclude(_ => _.Tasks), ["Bob", "Monitor", "Deploy", "Diana", "Frank"]);
        yield return () => ("ThenIncludeTake", _ => _.Departments.Include(_ => _.Employees).ThenInclude(_ => _.Tasks.Take(1)), ["Bob", "Monitor", "Alice", "Code review", "Charlie", "Diana", "Eve", "Frank"]);
        yield return () => ("BothTake", _ => _.Departments.Include(_ => _.Employees.Take(2)).ThenInclude(_ => _.Tasks.Take(1)), ["Bob", "Monitor", "Alice", "Code review", "Diana", "Eve", "Frank"]);
        yield return () => ("NoLimit", _ => _.Departments.Include(_ => _.Employees), ["Bob", "Alice", "Charlie", "Diana", "Eve", "Frank"]);
        yield return () => ("WherePredicateLimit", _ => _.Departments.Include(_ => _.Employees.Where(_ => _.Tasks.First().Title == "Monitor")), ["Bob"]);
    }

    [Test]
    [MethodDataSource(nameof(Includes))]
    public async Task Include((string Name, Func<TestDbContext, IQueryable<Department>> Query, string[] Expected) include)
    {
        await using var database = await ModuleInitializer.SqlInstance.Build($"Include_{include.Name}");
        await using var context = NewStrictContext(database);

        var departments = await include.Query(context).ToListAsync();

        var names = departments
            .SelectMany(_ => _.Employees)
            .SelectMany(_ => _.Tasks.Select(_ => _.Title).Prepend(_.Name));
        await Assert.That(names).IsEquivalentTo(include.Expected, CollectionOrdering.Matching);
    }

    // EF queries for these by the key, so there is only the one row to choose from. The filter is one of
    // IQueryable<object>, rather than of the entity.
    [Test]
    public async Task GetDatabaseValues_DoesNotApplyOrdering()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();
        var employee = await context.Employees.SingleAsync(_ => _.Name == "Bob");

        Recording.Start();
        await context.Entry(employee).GetDatabaseValuesAsync();
        context.Entry(employee).GetDatabaseValues();
        await context.Entry(employee).ReloadAsync();

        await Verify(Recording.Stop());
    }

    // Only a limit is ordered beneath a filter of a projection
    [Test]
    public async Task SelectThenWhere_DoesNotApplyOrdering()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        await context.Employees
            .Select(_ => new {_.Name})
            .Where(_ => _.Name != "Bob")
            .ToListAsync();

        await Verify(Recording.Stop());
    }

    [Test]
    public async Task Order_IsNotReplaced()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Order()
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Alice", "Bob", "Charlie", "Diana", "Eve", "Frank"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task OrderDescending_IsNotReplaced()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .OrderDescending()
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Frank", "Eve", "Diana", "Charlie", "Bob", "Alice"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task OrderDescendingInProjection_IsNotReplaced()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        var results = await context.Departments
            .Select(_ => _.Employees.OrderDescending().Select(_ => _.Name).ToList())
            .ToListAsync();

        await Assert.That(results.SelectMany(_ => _)).IsEquivalentTo(["Charlie", "Bob", "Alice", "Eve", "Diana", "Frank"], CollectionOrdering.Matching);
    }

    // The default ordering beneath it is discarded, so is not a repeat of the one that is configured
    [Test]
    public async Task Order_IsNotRedundant()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        var builder = new DbContextOptionsBuilder<TestDbContext>();
        builder.UseSqlServer(database.ConnectionString);
        builder.UseDefaultOrderBy(throwOnRedundantOrderBy: true);
        await using var context = new TestDbContext(builder.Options);

        var results = await context.Employees
            .OrderByDescending(_ => _.HireDate)
            .Order()
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Alice", "Bob", "Charlie", "Diana", "Eve", "Frank"], CollectionOrdering.Matching);
    }

    // EF does not keep an ordering beneath a Distinct, so the limit after it has none
    [Test]
    public async Task OrderByThenDistinctThenTake_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        var results = await context.Employees
            .OrderBy(_ => _.Name)
            .Take(4)
            .Distinct()
            .Take(2)
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Bob", "Diana"], CollectionOrdering.Matching);
    }

    // With no limit either, an ordering EF does not keep does not order the query, so the default
    // ordering is applied in its place
    [Test]
    public async Task OrderByThenDistinct_AppliesDefaultOrder()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();

        // EF Core warns of this ordering, since it does not keep it, and the tests throw for a warning
        var builder = new DbContextOptionsBuilder<TestDbContext>();
        builder.UseSqlServer(database.ConnectionString);
        builder.UseDefaultOrderBy();
        builder.ConfigureWarnings(_ => _.Ignore(CoreEventId.DistinctAfterOrderByWithoutRowLimitingOperatorWarning));
        await using var context = new TestDbContext(builder.Options);

        var results = await context.Employees
            .OrderBy(_ => _.Name)
            .Distinct()
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Frank", "Bob", "Diana", "Alice", "Eve", "Charlie"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task OrderByThenUnion_AppliesDefaultOrder()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        var results = await context.Employees
            .OrderBy(_ => _.Name)
            .Union(context.Employees)
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Frank", "Bob", "Diana", "Alice", "Eve", "Charlie"], CollectionOrdering.Matching);
    }

    // An ordering after the Distinct is kept
    [Test]
    public async Task DistinctThenOrderBy_IsNotReplaced()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        var results = await context.Employees
            .Distinct()
            .OrderBy(_ => _.Name)
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Alice", "Bob", "Charlie", "Diana", "Eve", "Frank"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ExecuteUpdateWithLimitInPredicate_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        await context.Departments
            .Where(_ => _.Employees.First().Name == "Bob")
            .ExecuteUpdateAsync(_ => _.SetProperty(_ => _.Name, "Updated"));

        var names = await context.Departments.Select(_ => _.Name).ToListAsync();
        await Assert.That(names).IsEquivalentTo(["Updated", "Sales", "HR"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ExecuteUpdateWithLimitInValue_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        await context.Departments
            .ExecuteUpdateAsync(_ => _.SetProperty(_ => _.Name, _ => _.Employees.First().Name));

        var names = await context.Departments.Select(_ => _.Name).ToListAsync();
        await Assert.That(names).IsEquivalentTo(["Bob", "Diana", "Frank"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ExecuteDeleteWithLimitInPredicate_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        await context.Departments
            .Where(_ => _.Employees.First().Name == "Bob")
            .ExecuteDeleteAsync();

        var names = await context.Departments.Select(_ => _.Name).ToListAsync();
        await Assert.That(names).IsEquivalentTo(["Sales", "HR"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task IncludeTake_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Departments
            .Include(_ => _.Employees.Take(1))
            .ToListAsync();

        await Verify(results);
    }

    [Test]
    public async Task GroupFirst_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .GroupBy(_ => _.DepartmentId)
            .Select(_ => _.First().Name)
            .OrderBy(_ => _)
            .ToListAsync();

        await Verify(results);
    }

    [Test]
    public async Task PredicateFirst_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Departments
            .Where(_ => _.Employees.First().Name == "Bob")
            .Select(_ => _.Name)
            .ToListAsync();

        await Verify(results);
    }

    [Test]
    public async Task UnionTake_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Where(_ => _.Name == "Eve")
            .Union(context.Employees.Take(1))
            .Select(_ => _.Name)
            .ToListAsync();

        await Verify(results);
    }

    [Test]
    public async Task TakeThenOrderBy_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .OrderBy(_ => _.Name)
            .Select(_ => _.Name)
            .ToListAsync();

        await Verify(results);
    }
}
