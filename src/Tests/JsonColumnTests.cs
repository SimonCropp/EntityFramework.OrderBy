// Ordering that reaches into a JSON mapped column. EF Core translates the property path to a
// read of the JSON document, so the default ordering applies the same way it does to a column.
public class JsonColumnTests
{
    static readonly SqlInstance<JsonDbContext> sqlInstance = new(
        constructInstance: builder =>
        {
            builder.UseDefaultOrderBy();
            return new(builder.Options);
        },
        buildTemplate: async context =>
        {
            await context.Database.EnsureCreatedAsync();

            context.Products.AddRange(
                new()
                {
                    Name = "Widget",
                    Metadata = new()
                    {
                        Rank = 3
                    },
                    Tags =
                    [
                        new() { Value = "gamma" },
                        new() { Value = "alpha" },
                        new() { Value = "beta" }
                    ]
                },
                new()
                {
                    Name = "Gadget",
                    Metadata = new()
                    {
                        Rank = 1
                    }
                },
                new()
                {
                    Name = "Doohickey",
                    Metadata = new()
                    {
                        Rank = 2
                    }
                });

            context.Articles.AddRange(
                new()
                {
                    Title = "Oldest",
                    Info = new()
                    {
                        Audit = new()
                        {
                            Modified = new(2023, 1, 1)
                        }
                    }
                },
                new()
                {
                    Title = "Newest",
                    Info = new()
                    {
                        Audit = new()
                        {
                            Modified = new(2025, 1, 1)
                        }
                    }
                },
                new()
                {
                    Title = "Middle",
                    Info = new()
                    {
                        Audit = new()
                        {
                            Modified = new(2024, 1, 1)
                        }
                    }
                });

            context.Items.AddRange(
                new()
                {
                    Name = "B-light",
                    Category = "B",
                    Details = new()
                    {
                        Weight = 1
                    }
                },
                new()
                {
                    Name = "A-heavy",
                    Category = "A",
                    Details = new()
                    {
                        Weight = 9
                    }
                },
                new()
                {
                    Name = "A-light",
                    Category = "A",
                    Details = new()
                    {
                        Weight = 2
                    }
                });

            await context.SaveChangesAsync();
        });

    [Test]
    public async Task JsonProperty_AppliesDefaultOrder()
    {
        await using var database = await sqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Products.ToListAsync();

        await Assert.That(results.Select(_ => _.Name)).IsEquivalentTo(["Gadget", "Doohickey", "Widget"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task NestedJsonProperty_AppliesDefaultOrder()
    {
        await using var database = await sqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Articles.ToListAsync();

        // Info.Audit.Modified descending, two owned types deep
        await Assert.That(results.Select(_ => _.Title)).IsEquivalentTo(["Newest", "Middle", "Oldest"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task MixedColumnAndJsonProperties_AppliesDefaultOrder()
    {
        await using var database = await sqlInstance.Build();
        await using var context = database.NewDbContext();

        Recording.Start();
        var results = await context.Items.ToListAsync();

        // Category ascending, then Details.Weight descending
        await Assert.That(results.Select(_ => _.Name)).IsEquivalentTo(["A-heavy", "A-light", "B-light"], CollectionOrdering.Matching);
        await Verify(results);
    }

    [Test]
    public async Task ExplicitOrdering_SuppressesJsonDefault()
    {
        await using var database = await sqlInstance.Build();
        await using var context = database.NewDbContext();

        var results = await context.Products
            .OrderBy(_ => _.Name)
            .ToListAsync();

        await Assert.That(results.Select(_ => _.Name)).IsEquivalentTo(["Doohickey", "Gadget", "Widget"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task JsonProperty_AppliesBeneathTake()
    {
        await using var database = await sqlInstance.Build();
        await using var context = database.NewDbContext();

        // The default ordering has to be applied before Take, otherwise an arbitrary row is taken
        var results = await context.Products
            .Take(1)
            .ToListAsync();

        await Assert.That(results.Single().Name).IsEqualTo("Gadget");
    }

    // A JSON mapped collection is read out of its parent's JSON document. EF Core throws on an
    // ordered Include over one in a tracking query, so it has to be left in document order.
    [Test]
    public async Task JsonCollection_KeepsDocumentOrder()
    {
        await using var database = await sqlInstance.Build();
        await using var context = database.NewDbContext();

        var results = await context.Products
            .Include(_ => _.Tags)
            .ToListAsync();

        var widget = results.Single(_ => _.Name == "Widget");
        await Assert.That(widget.Tags.Select(_ => _.Value)).IsEquivalentTo(["gamma", "alpha", "beta"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task JsonPath_SkipsIndexCreation()
    {
        await using var context = NewModelOnlyContext();

        // A JSON property is not a column of the entity's table, so there is nothing to index
        var product = context.Model.FindEntityType(typeof(JsonProduct))!;
        await Assert.That(product.GetIndexes()).IsEmpty();

        var article = context.Model.FindEntityType(typeof(JsonArticle))!;
        await Assert.That(article.GetIndexes()).IsEmpty();

        // A composite ordering is skipped whole when any one of its clauses reaches into JSON
        var item = context.Model.FindEntityType(typeof(JsonItem))!;
        await Assert.That(item.GetIndexes()).IsEmpty();
    }

    // Validation runs on the first query rather than when the model is built
    [Test]
    public async Task JsonOwnedTypes_DoNotRequireOrdering()
    {
        var builder = new DbContextOptionsBuilder<JsonRequiredContext>()
            .UseSqlServer("Server=.;Database=Test;");
        builder.UseDefaultOrderBy(requireOrderingForAllEntities: true);

        await using var context = new JsonRequiredContext(builder.Options);

        // The owned types behind a JSON column are not separately queryable,
        // so ordering must not be demanded for them
        await Assert.That(() => context.Entities.ToQueryString()).ThrowsNothing();
    }

    [Test]
    public async Task RedundantJsonOrderBy_Throws()
    {
        await using var context = new JsonRedundantContext(redundantOptions);

        var exception = Assert.ThrowsExactly<Exception>(
            () => context.Entities
                .OrderBy(_ => _.Meta.Rank)
                .ToQueryString());

        await Assert.That(exception.Message).Contains("JsonRedundantEntity");
        await Assert.That(exception.Message).Contains("OrderBy(Meta.Rank)");
    }

    [Test]
    public async Task DifferentJsonOrderBy_DoesNotThrow()
    {
        await using var context = new JsonRedundantContext(redundantOptions);

        // A different property of the same JSON column is not the configured ordering
        await Assert.That(
            () => context.Entities
                .OrderBy(_ => _.Meta.Label)
                .ToQueryString()).ThrowsNothing();
    }

    static readonly DbContextOptions<JsonRedundantContext> redundantOptions = BuildRedundantOptions();

    static DbContextOptions<JsonRedundantContext> BuildRedundantOptions()
    {
        var builder = new DbContextOptionsBuilder<JsonRedundantContext>()
            .UseSqlServer("Server=.;Database=Test;");
        builder.UseDefaultOrderBy(throwOnRedundantOrderBy: true);
        return builder.Options;
    }

    static JsonDbContext NewModelOnlyContext()
    {
        var builder = new DbContextOptionsBuilder<JsonDbContext>()
            .UseSqlServer("Server=.;Database=Test;");
        builder.UseDefaultOrderBy();
        return new(builder.Options);
    }

    public static IEnumerable<Func<(string Name, Func<IQueryable<JsonShared>, IQueryable<int>> Query, int[] Expected)>> SharedLimits()
    {
        // The document is 3, 1, 2
        yield return () => ("First", _ => _.Where(_ => _.Tags.First().Rank == 3).Select(_ => _.Tags.Count), [3]);
        yield return () => ("ElementAt", _ => _.Where(_ => _.Tags.ElementAt(1).Rank == 1).Select(_ => _.Tags.Count), [3]);
        yield return () => ("Skip", _ => _.Where(_ => _.Tags.Skip(2).Any(_ => _.Rank == 2)).Select(_ => _.Tags.Count), [3]);
        yield return () => ("AsQueryable", _ => _.Where(_ => _.Tags.AsQueryable().First().Rank == 3).Select(_ => _.Tags.Count), [3]);
        yield return () => ("SelectFirst", _ => _.Select(_ => _.Tags.First().Rank), [3]);
        yield return () => ("SelectMany", _ => _.SelectMany(_ => _.Tags).Select(_ => _.Rank), [1, 2, 3]);
        yield return () => ("SelectManyTake", _ => _.SelectMany(_ => _.Tags).Select(_ => _.Rank).Take(2), [1, 2]);
    }

    // A limit of a collection in a JSON document is by its position in the document
    [Test]
    [MethodDataSource(nameof(SharedLimits))]
    public async Task LimitOfDocument_KeepsDocumentOrder((string Name, Func<IQueryable<JsonShared>, IQueryable<int>> Query, int[] Expected) limit)
    {
        var builder = new DbContextOptionsBuilder<JsonSharedTableContext>();
        builder.UseSqlServer("Server=unused");
        builder.UseDefaultOrderBy();
        await using var table = new JsonSharedTableContext(builder.Options);
        await Assert.That(table.Model.FindEntityType(typeof(JsonSharedTag))).IsNotNull();

        await using var database = await sharedInstance.Build($"LimitOfDocument_{limit.Name}");
        await using var context = database.NewDbContext();

        var result = await limit.Query(context.Shared).ToListAsync();

        await Assert.That(result).IsEquivalentTo(limit.Expected, CollectionOrdering.Matching);
    }

    static readonly SqlInstance<JsonSharedDocumentContext> sharedInstance = new(
        constructInstance: builder =>
        {
            builder.UseDefaultOrderBy();
            return new(builder.Options);
        },
        buildTemplate: async context =>
        {
            await context.Database.EnsureCreatedAsync();
            context.Shared.Add(
                new()
                {
                    Tags =
                    [
                        new() { Id = 1, Rank = 3 },
                        new() { Id = 2, Rank = 1 },
                        new() { Id = 3, Rank = 2 }
                    ]
                });
            await context.SaveChangesAsync();
        });
}

public class JsonProduct
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public JsonProductMetadata Metadata { get; set; } = new();
    public List<JsonProductTag> Tags { get; set; } = [];
}

public class JsonProductMetadata
{
    public int Rank { get; set; }
    public string Label { get; set; } = "";
}

public class JsonProductTag
{
    public string Value { get; set; } = "";
}

public class JsonArticle
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public JsonArticleInfo Info { get; set; } = new();
}

public class JsonArticleInfo
{
    public JsonArticleAudit Audit { get; set; } = new();
}

public class JsonArticleAudit
{
    public DateTime Modified { get; set; }
}

public class JsonItem
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public JsonItemDetails Details { get; set; } = new();
}

public class JsonItemDetails
{
    public int Weight { get; set; }
}

public class JsonRedundantEntity
{
    public int Id { get; set; }
    public JsonRedundantMeta Meta { get; set; } = new();
}

public class JsonRedundantMeta
{
    public int Rank { get; set; }
    public string Label { get; set; } = "";
}

public class JsonRequiredEntity
{
    public int Id { get; set; }
    public JsonRequiredMeta Meta { get; set; } = new();
}

public class JsonRequiredMeta
{
    public int Rank { get; set; }
}

public class JsonShared
{
    public int Id { get; set; }
    public List<JsonSharedTag> Tags { get; set; } = [];
}

public class JsonSharedTag
{
    public int Id { get; set; }
    public int Rank { get; set; }
}

// Ordering is stored by CLR type, so a type that is an entity in one context, and in a JSON document
// in another, has a default ordering in both
class JsonSharedTableContext(DbContextOptions<JsonSharedTableContext> options) :
    DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder model) =>
        model.Entity<JsonSharedTag>().OrderBy(_ => _.Rank);
}

class JsonSharedDocumentContext(DbContextOptions<JsonSharedDocumentContext> options) :
    DbContext(options)
{
    public DbSet<JsonShared> Shared => Set<JsonShared>();

    protected override void OnConfiguring(DbContextOptionsBuilder builder) =>
        builder.ConfigureWarnings(_ => _.Ignore(RelationalEventId.OwnedEntityMappedToJsonCollectionWarning));

    protected override void OnModelCreating(ModelBuilder model) =>
        model.Entity<JsonShared>().OwnsMany(_ => _.Tags, _ => _.ToJson());
}

class JsonRedundantContext(DbContextOptions<JsonRedundantContext> options) :
    DbContext(options)
{
    public DbSet<JsonRedundantEntity> Entities => Set<JsonRedundantEntity>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        var entity = model.Entity<JsonRedundantEntity>();
        entity.OwnsOne(_ => _.Meta, _ => _.ToJson());
        entity.OrderBy(_ => _.Meta.Rank);
    }
}

class JsonRequiredContext(DbContextOptions<JsonRequiredContext> options) :
    DbContext(options)
{
    public DbSet<JsonRequiredEntity> Entities => Set<JsonRequiredEntity>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        var entity = model.Entity<JsonRequiredEntity>();
        entity.OwnsOne(_ => _.Meta, _ => _.ToJson());
        entity.OrderBy(_ => _.Meta.Rank);
    }
}

public class JsonDbContext(DbContextOptions<JsonDbContext> options) :
    DbContext(options)
{
    public DbSet<JsonProduct> Products => Set<JsonProduct>();
    public DbSet<JsonArticle> Articles => Set<JsonArticle>();
    public DbSet<JsonItem> Items => Set<JsonItem>();

    // EF Core 11 warns that an owned collection mapped to JSON is obsolete, and EfLocalDb turns
    // every warning into an exception. Owned JSON collections are still supported and still in
    // use, so Tags stays an owned collection to keep covering how they are ordered.
    protected override void OnConfiguring(DbContextOptionsBuilder builder) =>
        builder.ConfigureWarnings(_ => _.Ignore(RelationalEventId.OwnedEntityMappedToJsonCollectionWarning));

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        var product = model.Entity<JsonProduct>();
        product.OwnsOne(_ => _.Metadata, _ => _.ToJson());
        product.OwnsMany(_ => _.Tags, _ => _.ToJson());
        product.OrderBy(_ => _.Metadata.Rank);

        var article = model.Entity<JsonArticle>();
        article.OwnsOne(
            _ => _.Info,
            owned =>
            {
                owned.ToJson();
                owned.OwnsOne(_ => _.Audit);
            });
        article.OrderByDescending(_ => _.Info.Audit.Modified);

        var item = model.Entity<JsonItem>();
        item.OwnsOne(_ => _.Details, _ => _.ToJson());
        item.Property(_ => _.Category).HasMaxLength(450);
        item.OrderBy(_ => _.Category)
            .ThenByDescending(_ => _.Details.Weight);
    }
}
