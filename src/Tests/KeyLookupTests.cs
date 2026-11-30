// A First that is filtered to a primary key has only the one row to choose from, so ordering it is
// pointless work. Find is one, since EF Core runs it as a FirstOrDefault of the key.
public class KeyLookupTests
{
    // Employees in default order of HireDate descending:
    // Frank, Bob, Diana, Alice, Eve, Charlie
    // Employees in key order:
    // Alice, Bob, Charlie, Diana, Eve, Frank

    [Test]
    public async Task Find_DoesNotApplyOrdering()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var found = await context.Employees.FindAsync(2);
        context.ChangeTracker.Clear();
        var foundSynchronously = context.Employees.Find(2);
        var sql = Recording.Stop();

        await Assert.That(found!.Name).IsEqualTo("Bob");
        await Assert.That(foundSynchronously!.Name).IsEqualTo("Bob");
        await Verify(sql);
    }

    [Test]
    public async Task KeyPredicate_DoesNotApplyOrdering()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var first = await context.Employees.FirstOrDefaultAsync(_ => _.Id == 2);
        var filtered = await context.Employees
            .Where(_ => _.Id == 2)
            .Select(_ => _.Name)
            .FirstAsync();
        var narrowed = await context.Employees.FirstAsync(_ => 2 == _.Id && _.Salary > 0);
        var sql = Recording.Stop();

        await Assert.That(first!.Name).IsEqualTo("Bob");
        await Assert.That(filtered).IsEqualTo("Bob");
        await Assert.That(narrowed.Name).IsEqualTo("Bob");
        await Verify(sql);
    }

    // Neither is filtered to the one row, so each is still chosen by the default ordering
    [Test]
    public async Task OtherPredicate_AppliesOrdering()
    {
        await using var database = await ModuleInitializer.SqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var ofDepartment = await context.Employees.FirstAsync(_ => _.DepartmentId == 1);
        var eitherKey = await context.Employees.FirstAsync(_ => _.Id == 2 || _.Id == 6);
        var sql = Recording.Stop();

        await Assert.That(ofDepartment.Name).IsEqualTo("Bob");
        await Assert.That(eitherKey.Name).IsEqualTo("Frank");
        await Verify(sql);
    }
}
