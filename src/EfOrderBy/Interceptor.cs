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
            queryWithOrderedIncludes = visitor.Visit(queryWithOrderedIncludes);
        }

        if (hasOrdering)
        {
            if (detectRedundantOrdering)
            {
                RedundantOrder.Validate(query);
            }

            return queryWithOrderedIncludes;
        }

        var withOrderedLimits = OrderRowLimits(queryWithOrderedIncludes, model);
        return ApplyOrdering(withOrderedLimits, model);
    }

    /// <summary>
    /// Orders beneath every row limit on the chain, whatever is applied after it.
    /// </summary>
    /// <remarks>
    /// A limit chooses which rows come back, so its source has to be ordered even when what comes
    /// after it does not depend on order, such as a Single or a Sum, or replaces the order, such as
    /// a GroupBy. Those are otherwise left alone, so ordering the query as a whole does not reach a
    /// limit that is beneath one.
    /// </remarks>
    static Expression OrderRowLimits(Expression query, IModel model)
    {
        if (query is not MethodCallExpression call ||
            !IsOperator(call))
        {
            return query;
        }

        var source = OrderRowLimits(call.Arguments[0], model);
        if (IsRowLimit(call))
        {
            source = ApplyOrdering(source, model);
        }

        return WithSource(call, source);
    }

    // Only static operators compose a chain, and the source is always their first argument
    static bool IsOperator(MethodCallExpression call) =>
        call.Method.IsStatic &&
        call.Arguments.Count > 0 &&
        typeof(IQueryable).IsAssignableFrom(call.Arguments[0].Type);

    /// <summary>
    /// Operators that choose which rows come back by their position. Single is not one, since it
    /// throws when there is more than the row it returns.
    /// </summary>
    static bool IsRowLimit(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(Queryable) &&
        call.Method.Name is
            "Skip" or
            "Take" or
            "First" or
            "FirstOrDefault" or
            "Last" or
            "LastOrDefault" or
            "ElementAt" or
            "ElementAtOrDefault";

    /// <summary>
    /// Operators the default ordering has to be applied beneath rather than after.
    /// </summary>
    /// <remarks>
    /// Select projects the entity away. Reverse reverses the ordering beneath it, so one after it
    /// would undo it. EF Core replaces ordering that sits outside an Include with key ordering. The
    /// rest only tag the query and pass their source through unchanged.
    /// </remarks>
    static bool ShouldOrderBefore(MethodCallExpression call)
    {
        var declaringType = call.Method.DeclaringType;
        var name = call.Method.Name;

        if (declaringType == typeof(Queryable))
        {
            return name is
                "Select" or
                "Reverse";
        }

        if (declaringType == typeof(EntityFrameworkQueryableExtensions))
        {
            return name is
                "Include" or
                "ThenInclude" or
                "AsTracking" or
                "AsNoTracking" or
                "AsNoTrackingWithIdentityResolution" or
                "AsSingleQuery" or
                "AsSplitQuery" or
                "IgnoreAutoIncludes" or
                "IgnoreQueryFilters" or
                "TagWith" or
                "TagWithCallSite";
        }

        return false;
    }

    // Not cached. A query root is already IQueryable<T>, so the fast path below is two type
    // comparisons, which is cheaper than a dictionary lookup and does not pin every type it
    // is handed for the life of the process.
    static Type? GetQueryElementType(Type type)
    {
        if (type.IsGenericType)
        {
            var genericDef = type.GetGenericTypeDefinition();
            if (genericDef == typeof(IQueryable<>) ||
                genericDef == typeof(IOrderedQueryable<>))
            {
                return type.GetGenericArguments()[0];
            }
        }

        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType &&
                iface.GetGenericTypeDefinition() == typeof(IQueryable<>))
            {
                return iface.GetGenericArguments()[0];
            }
        }

        return null;
    }

    static Expression ApplyOrdering(Expression query, IModel model)
    {
        if (query is MethodCallExpression call)
        {
            // The source of the limit is already ordered, and ordering after it would sort the rows
            // that were chosen rather than choose from sorted ones
            if (IsRowLimit(call))
            {
                return query;
            }

            // Push past everything the ordering has to precede, then rebuild the chain around it
            if (ShouldOrderBefore(call))
            {
                return WithSource(call, ApplyOrdering(call.Arguments[0], model));
            }
        }

        // The entity type has to come from the source the ordering is applied to, not from the
        // result type, which may be a projection, a single entity, or a limited page
        var elementType = GetQueryElementType(query.Type);
        if (elementType == null ||
            model.FindEntityType(elementType) == null ||
            Configuration.TryGet(elementType) is not { Clauses.Count: > 0 } configuration)
        {
            return query;
        }

        return AppendOrdering(query, configuration);
    }

    static MethodCallExpression WithSource(MethodCallExpression call, Expression source)
    {
        var arguments = call.Arguments.ToArray();
        arguments[0] = source;
        return call.Update(call.Object, arguments);
    }

    static Expression AppendOrdering(Expression source, Configuration configuration)
    {
        var result = source;

        foreach (var clause in configuration.Clauses)
        {
            result = clause.AppendQueryableOrder(result);
        }

        return result;
    }
}
