/// <summary>
/// Interceptor that applies default ordering to queries that don't have explicit OrderBy.
/// </summary>
sealed class Interceptor : IQueryExpressionInterceptor
{
    public Expression QueryCompilationStarting(Expression query, QueryExpressionEventData eventData)
    {
        var context = eventData.Context;
        if (context == null)
        {
            return query;
        }

        var model = context.Model;

        // Both of the options below live on the same extension, so resolve it once
        var extension = context.GetService<IDbContextOptions>()
            .FindExtension<OrderRequiredExtension>();

        RequiredOrder.Validate(context, extension);

        // Read per query rather than when the options are built, so a module initializer that
        // runs after some options were already built still takes effect
        var detectRedundantOrdering = extension?.ThrowOnRedundantOrderBy ??
                                      OrderBySettings.ThrowOnRedundantOrderBy;

        // Analyze the query for ordering, includes and projections in a single pass
        var (hasOrdering, hasInclude, hasSelect) = QueryAnalyzer.Analyze(query);

        var limits = new RowLimitOrderingApplicator(model);

        // Before anything is added to the query, since the default ordering a limit is then given
        // would be taken for one that repeats it
        if (detectRedundantOrdering)
        {
            limits.ValidateOrderings(query);
        }

        var queryWithOrderedIncludes = query;

        // Ordering nested collections rewrites the whole tree, so only do it when there is an
        // Include or a projection to rewrite. None of the flags above can change as a result, since
        // the rewrites only touch the inside of Include and Select lambdas.
        if (hasInclude)
        {
            var visitor = new IncludeOrderingApplicator(model, detectRedundantOrdering);
            queryWithOrderedIncludes = visitor.Visit(queryWithOrderedIncludes);
        }

        if (hasSelect)
        {
            var visitor = new ProjectionOrderingApplicator(model, detectRedundantOrdering);
            queryWithOrderedIncludes = visitor.Apply(queryWithOrderedIncludes);
        }

        // After the others, since a limit inside an Include or a Select that they have ordered is
        // then left as it is
        var withOrderedLimits = limits.Visit(queryWithOrderedIncludes);

        if (hasOrdering)
        {
            if (detectRedundantOrdering)
            {
                RedundantOrder.Validate(query);
            }

            return withOrderedLimits;
        }

        return limits.ApplyOrdering(withOrderedLimits);
    }
}
