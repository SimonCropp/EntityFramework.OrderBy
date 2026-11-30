// The default ordering has to be applied before any operator that chooses rows, otherwise
// an arbitrary subset is chosen first and only then sorted.
public class RowLimitingTests
{
    // Employees in default order of HireDate descending:
    // Frank, Bob, Diana, Alice, Eve, Charlie

    [Test]
    public async Task Take_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .ToListAsync();

        await Assert.That(results.Select(_ => _.Name)).IsEquivalentTo(["Frank", "Bob", "Diana"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task SkipTake_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Skip(1)
            .Take(2)
            .ToListAsync();

        await Assert.That(results.Select(_ => _.Name)).IsEquivalentTo(["Bob", "Diana"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task IncludeThenPage_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Departments
            .Include(_ => _.Employees)
            .Skip(1)
            .Take(1)
            .ToListAsync();

        // Departments in default order are Engineering, Sales, HR
        await Assert.That(results.Single().Name).IsEqualTo("Sales");

        // The included collection keeps its own default ordering
        await Assert.That(results[0].Employees.Select(_ => _.Name)).IsEquivalentTo(["Diana", "Eve"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task First_AppliesDefaultOrder()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees.FirstAsync();

        await Assert.That(result.Name).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task FirstOrDefaultWithPredicate_AppliesDefaultOrder()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees.FirstOrDefaultAsync(_ => _.Salary > 70000);

        // Of Alice, Bob, Charlie and Eve, Bob was hired most recently
        await Assert.That(result!.Name).IsEqualTo("Bob");
        await Verify(result);
    }

    [Test]
    public async Task SelectThenFirst_AppliesDefaultOrderToSource()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Select(_ => _.Name)
            .FirstAsync();

        await Assert.That(result).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task ElementAt_AppliesDefaultOrder()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees.ElementAtAsync(2);

        await Assert.That(result.Name).IsEqualTo("Diana");
        await Verify(result);
    }

    [Test]
    public async Task Count_DoesNotApplyOrdering()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees.CountAsync();

        // Ordering an aggregate is pointless work, so it must be left alone
        await Assert.That(result).IsEqualTo(6);
        await Verify(result);
    }

    [Test]
    public async Task Single_DoesNotApplyOrdering()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees.SingleAsync(_ => _.Name == "Eve");

        // Single matches at most one row, so ordering it is pointless work
        await Assert.That(result.Salary).IsEqualTo(72000);
        await Verify(result);
    }

    // A limit has to be ordered whatever is applied after it. Each of these operators is left
    // alone, or ordered on top, when there is no limit beneath it.

    [Test]
    public async Task TakeThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(1)
            .SingleAsync();

        await Assert.That(result.Name).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task TakeThenSingleOrDefault_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(1)
            .SingleOrDefaultAsync();

        await Assert.That(result!.Name).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task TakeThenSingleWithPredicate_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(2)
            .SingleAsync(_ => _.Salary > 70000);

        await Assert.That(result.Name).IsEqualTo("Bob");
        await Verify(result);
    }

    [Test]
    public async Task SkipTakeThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Skip(1)
            .Take(1)
            .SingleAsync();

        await Assert.That(result.Name).IsEqualTo("Bob");
        await Verify(result);
    }

    [Test]
    public async Task TakeThenSelectThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(1)
            .Select(_ => _.Name)
            .SingleAsync();

        await Assert.That(result).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task SelectThenTakeThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Select(_ => _.Name)
            .Take(1)
            .SingleAsync();

        await Assert.That(result).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task WhereThenTakeThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Where(_ => _.Salary > 70000)
            .Take(1)
            .SingleAsync();

        await Assert.That(result.Name).IsEqualTo("Bob");
        await Verify(result);
    }

    [Test]
    public async Task TakeThenIncludeThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(1)
            .Include(_ => _.Tasks)
            .AsNoTracking()
            .SingleAsync();

        await Assert.That(result.Name).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task TakeThenTakeThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .Take(1)
            .SingleAsync();

        await Assert.That(result.Name).IsEqualTo("Frank");
        await Verify(result);
    }

    // The ordering of the first limit does not survive the Distinct, so the second needs its own
    [Test]
    public async Task TakeThenDistinctThenTakeThenSingle_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .Distinct()
            .Take(1)
            .SingleAsync();

        await Assert.That(result.Name).IsEqualTo("Frank");
        await Verify(result);
    }

    [Test]
    public async Task TakeThenCount_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .CountAsync();

        await Assert.That(result).IsEqualTo(3);
        await Verify(result);
    }

    [Test]
    public async Task TakeThenCountWithPredicate_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .CountAsync(_ => _.Salary > 80000);

        await Assert.That(result).IsEqualTo(1);
        await Verify(result);
    }

    [Test]
    public async Task TakeThenWhereThenCount_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .Where(_ => _.Salary > 80000)
            .CountAsync();

        await Assert.That(result).IsEqualTo(1);
        await Verify(result);
    }

    [Test]
    public async Task TakeThenAnyWithPredicate_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .AnyAsync(_ => _.Name == "Charlie");

        await Assert.That(result).IsFalse();
        await Verify(result);
    }

    [Test]
    public async Task TakeThenAll_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .AllAsync(_ => _.Salary < 90000);

        await Assert.That(result).IsTrue();
        await Verify(result);
    }

    [Test]
    public async Task TakeThenSum_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .SumAsync(_ => _.Salary);

        await Assert.That(result).IsEqualTo(220000);
        await Verify(result);
    }

    [Test]
    public async Task TakeThenMax_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .MaxAsync(_ => _.Salary);

        await Assert.That(result).IsEqualTo(85000);
        await Verify(result);
    }

    [Test]
    public async Task TakeThenAverage_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(2)
            .AverageAsync(_ => _.Salary);

        await Assert.That(result).IsEqualTo(75000);
        await Verify(result);
    }

    [Test]
    public async Task TakeThenContains_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Take(3)
            .Select(_ => _.Name)
            .ContainsAsync("Frank");

        await Assert.That(result).IsTrue();
        await Verify(result);
    }

    [Test]
    public async Task TakeThenWhere_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .Where(_ => _.Salary > 66000)
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Bob", "Diana"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task TakeThenSelectThenWhere_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .Select(_ => new
            {
                _.Name,
                _.Salary
            })
            .Where(_ => _.Salary > 66000)
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Bob", "Diana"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task TakeThenDistinct_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .Distinct()
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Frank", "Bob", "Diana"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task TakeThenGroupBy_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .GroupBy(_ => _.DepartmentId)
            .Select(_ => _.Key)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo([1, 2, 3]);
        await Verify(results);
    }

    [Test]
    public async Task TakeThenSelectMany_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(2)
            .SelectMany(_ => _.Tasks)
            .Select(_ => _.Title)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Monitor", "Deploy"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task TakeThenJoin_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .Join(
                context.Departments,
                _ => _.DepartmentId,
                _ => _.Id,
                (employee, department) => employee.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Frank", "Bob", "Diana"]);
        await Verify(results);
    }

    [Test]
    public async Task TakeThenUnion_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(2)
            .Union(context.Employees.Where(_ => _.Name == "Eve"))
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Frank", "Bob", "Eve"]);
        await Verify(results);
    }

    [Test]
    public async Task TakeThenConcat_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(2)
            .Select(_ => _.Name)
            .Concat(context.Employees.Where(_ => _.Name == "Eve").Select(_ => _.Name))
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Frank", "Bob", "Eve"]);
        await Verify(results);
    }

    // An ordering after the Reverse would undo it
    [Test]
    public async Task TakeThenReverse_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Take(3)
            .Reverse()
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Diana", "Bob", "Frank"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task Reverse_OrdersBeforeReversing()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Employees
            .Reverse()
            .Select(_ => _.Name)
            .ToListAsync();

        await Assert.That(results).IsEquivalentTo(["Charlie", "Eve", "Alice", "Diana", "Bob", "Frank"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task ReverseThenTakeThenSingle_OrdersBeforeReversing()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var result = await context.Employees
            .Reverse()
            .Take(1)
            .SingleAsync();

        await Assert.That(result.Name).IsEqualTo("Charlie");
        await Verify(result);
    }

    [Test]
    public async Task TakeThenExecuteDelete_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        // Priority ascending: Code review and Monitor
        await context.EmployeeTasks
            .Take(2)
            .ExecuteDeleteAsync();
        var sql = Recording.Stop();

        var remaining = await context.EmployeeTasks.Select(_ => _.Title).ToListAsync();
        await Assert.That(remaining).IsEquivalentTo(["Design", "Testing", "Deploy"]);
        await Verify(sql);
    }

    [Test]
    public async Task TakeThenExecuteUpdate_OrdersBeforeLimiting()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        // HireDate descending: Frank
        await context.Employees
            .Take(1)
            .ExecuteUpdateAsync(_ => _.SetProperty(_ => _.Salary, 1));
        var sql = Recording.Stop();

        var updated = await context.Employees.Where(_ => _.Salary == 1).Select(_ => _.Name).ToListAsync();
        await Assert.That(updated).IsEquivalentTo(["Frank"]);
        await Verify(sql);
    }

    // An ordering that does nothing can be set to throw, so only the limit is ordered
    [Test]
    public async Task TakeThenSingle_DoesNotAddOrderingThatIsDiscarded()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        var builder = new DbContextOptionsBuilder<TestDbContext>();
        builder.UseSqlServer(database.ConnectionString);
        builder.UseDefaultOrderBy();
        builder.ThrowOnAntiPatterns(_ => _.ThrowOnDiscardedOrderBy = true);
        await using var context = new TestDbContext(builder.Options);

        var limited = await context.Employees.Take(1).SingleAsync();
        var unlimited = await context.Employees.SingleAsync(_ => _.Name == "Eve");

        await Assert.That(limited.Name).IsEqualTo("Frank");
        await Assert.That(unlimited.Name).IsEqualTo("Eve");
    }
}
