using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;
// ReSharper disable ReplaceWithSingleCallToFirst

// What the applicator does to an expression, for the cases a query cannot show. None of these needs
// a database.
public class RowLimitOrderingApplicatorTests
{
    // EF Core does not translate a list of entities that a query reads row by row, so there is no
    // query to run. The list is in the order it is in, whatever the default ordering of its entity.
    [Test]
    public async Task CapturedList_IsNotOrdered()
    {
        await using var context = NewModelOnlyContext();
        var applicator = new RowLimitOrderingApplicator(context.Model);

        List<Employee> employees = [];
        Expression<Func<Department, Employee>> captured = _ => employees.Where(employee => employee.DepartmentId == _.Id).First();
        Expression<Func<Department, Employee>> navigation = _ => _.Employees.Where(employee => employee.DepartmentId == _.Id).First();

        await Assert.That(ReferenceEquals(applicator.Visit(captured), captured)).IsTrue();
        await Assert.That(applicator.Visit(navigation).ToString()).Contains("OrderByDescending");
    }

    // By the time the interceptor is given a query, EF Core has replaced a captured list with a
    // parameter
    [Test]
    public async Task ParameterList_IsNotOrdered()
    {
        await using var context = NewModelOnlyContext();
        var applicator = new RowLimitOrderingApplicator(context.Model);

        var parameter = new QueryParameterExpression("employees", typeof(List<Employee>));
        var first = Expression.Call(typeof(Enumerable), nameof(Enumerable.First), [typeof(Employee)], parameter);

        await Assert.That(ReferenceEquals(applicator.Visit(first), first)).IsTrue();
    }

    // AsSplitQuery and AsSingleQuery only say how collections are loaded, so the ordering goes
    // beneath them the same as it does the operators that tag a query
    [Test]
    public async Task SplitQuery_IsOrderedBeneath()
    {
        await using var context = NewModelOnlyContext();
        var applicator = new RowLimitOrderingApplicator(context.Model);

        var split = context.Departments.Include(_ => _.Employees).AsSplitQuery();
        var single = context.Departments.AsSingleQuery();

        await Assert.That(Chain(applicator.ApplyOrdering(split.Expression))).IsEquivalentTo(["AsSplitQuery", "Include", "OrderBy"], CollectionOrdering.Matching);
        await Assert.That(Chain(applicator.ApplyOrdering(single.Expression))).IsEquivalentTo(["AsSingleQuery", "OrderBy"], CollectionOrdering.Matching);
    }

    // Every property of a key has to be matched for there to be the one row
    [Test]
    public async Task CompositeKey_IsALookupOnlyWhenWhole()
    {
        var builder = new DbContextOptionsBuilder<CompositeKeyContext>();
        builder.UseSqlServer("Server=unused");
        builder.UseDefaultOrderBy();
        await using var context = new CompositeKeyContext(builder.Options);
        var applicator = new RowLimitOrderingApplicator(context.Model);

        Expression<Func<IQueryable<CompositeKeyRow>, CompositeKeyRow>> whole = _ => _.First(_ => _.Tenant == 1 && _.Number == 2);
        Expression<Func<IQueryable<CompositeKeyRow>, CompositeKeyRow>> filtered = _ => _.Where(_ => _.Number == 2 && _.Tenant == 1).First();
        Expression<Func<IQueryable<CompositeKeyRow>, CompositeKeyRow>> part = _ => _.First(_ => _.Tenant == 1);
        Expression<Func<IQueryable<CompositeKeyRow>, CompositeKeyRow>> either = _ => _.First(_ => _.Tenant == 1 || _.Number == 2);
        Expression<Func<IQueryable<CompositeKeyRow>, CompositeKeyRow>> ofTheRow = _ => _.First(_ => _.Tenant == _.Number && _.Number == 2);

        await Assert.That(ReferenceEquals(applicator.Visit(whole), whole)).IsTrue();
        await Assert.That(ReferenceEquals(applicator.Visit(filtered), filtered)).IsTrue();
        await Assert.That(applicator.Visit(part).ToString()).Contains("OrderBy");
        await Assert.That(applicator.Visit(either).ToString()).Contains("OrderBy");
        await Assert.That(applicator.Visit(ofTheRow).ToString()).Contains("OrderBy");
    }

    // The names of the operators of a query, outermost first
    static List<string> Chain(Expression expression)
    {
        var names = new List<string>();
        while (expression is MethodCallExpression call)
        {
            names.Add(call.Method.Name);
            expression = call.Arguments[0];
        }

        return names;
    }

    static TestDbContext NewModelOnlyContext()
    {
        var builder = new DbContextOptionsBuilder<TestDbContext>();
        builder.UseSqlServer("Server=unused");
        builder.UseDefaultOrderBy();
        return new(builder.Options);
    }
}

public class CompositeKeyRow
{
    public int Tenant { get; set; }
    public int Number { get; set; }
    public string Name { get; set; } = "";
}

class CompositeKeyContext(DbContextOptions<CompositeKeyContext> options) :
    DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        var row = model.Entity<CompositeKeyRow>();
        row.HasKey(_ => new {_.Tenant, _.Number});
        row.Property(_ => _.Name).HasMaxLength(450);
        row.OrderBy(_ => _.Name);
    }
}
