/// <summary>
/// Visitor that applies default ordering beneath the operators that choose which rows come back by
/// their position, wherever they are in the query.
/// </summary>
/// <remarks>
/// A limit chooses which rows come back, so its source has to be ordered whatever comes after it. A
/// Single or a Sum does not depend on order, a GroupBy or an explicit OrderBy replaces it, and the
/// query a lambda or the second source of a Union is for can have an ordering of its own, but the
/// rows that get that far are still the ones the limit chose.
/// The source of a limit is otherwise ordered the same as a query is: not where it is explicitly
/// ordered, and beneath the operators that project the entity away.
/// </remarks>
sealed class RowLimitOrderingApplicator(IModel model) :
    ExpressionVisitor
{
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        var visited = (MethodCallExpression) base.VisitMethodCall(node);

        // Read from the source as it was written, since one that has been visited has the default
        // ordering of the limits beneath it
        if (!IsRowLimit(visited) ||
            IsOrdered(node.Arguments[0]))
        {
            return visited;
        }

        return WithSource(visited, ApplyOrdering(visited.Arguments[0], isLimited: true));
    }

    /// <summary>
    /// Applies the default ordering to a query, beneath the operators it has to precede.
    /// </summary>
    /// <param name="query">The query to order.</param>
    /// <param name="isLimited">Whether it is the source of a limit.</param>
    public Expression ApplyOrdering(Expression query, bool isLimited = false)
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
                return WithSource(call, ApplyOrdering(call.Arguments[0], isLimited));
            }
        }

        // The entity type has to come from the source the ordering is applied to, not from the
        // result type, which may be a projection, a single entity, or a limited page
        var elementType = GetElementType(query.Type);
        if (elementType == null)
        {
            return query;
        }

        if (GetConfiguration(elementType) is { } configuration)
        {
            // A list that was captured, and a document, are in the order they are in
            if (!IsOfDatabase(query) ||
                IsOfDocument(query))
            {
                return query;
            }

            return AppendOrdering(query, configuration);
        }

        // The rows a projection was filtered to are in the order of those it was made from
        if (isLimited &&
            query is MethodCallExpression where &&
            IsFilteredProjection(where))
        {
            return WithSource(where, ApplyOrdering(where.Arguments[0], isLimited));
        }

        return query;
    }

    // Not any filter of something that is not an entity, since EF Core filters an entity as an object
    // when it gets the database values of one
    static bool IsFilteredProjection(MethodCallExpression call)
    {
        while (IsLinq(call) &&
               call.Method.Name == "Where" &&
               call.Arguments[0] is MethodCallExpression source)
        {
            if (IsLinq(source) &&
                source.Method.Name == "Select")
            {
                return true;
            }

            call = source;
        }

        return false;
    }

    /// <summary>
    /// Operators that choose which rows come back by their position. Single is not one, since it
    /// throws when there is more than the row it returns.
    /// </summary>
    static bool IsRowLimit(MethodCallExpression call) =>
        IsLinq(call) &&
        call.Method.Name is
            "Skip" or
            "Take" or
            "First" or
            "FirstOrDefault" or
            "Last" or
            "LastOrDefault" or
            "ElementAt" or
            "ElementAtOrDefault";

    static bool IsLinq(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(Queryable) ||
        call.Method.DeclaringType == typeof(Enumerable);

    /// <summary>
    /// Whether the source of a limit is explicitly ordered, by an ordering EF Core has kept.
    /// </summary>
    static bool IsOrdered(Expression source)
    {
        while (source is MethodCallExpression { Method.IsStatic: true, Arguments.Count: > 0 } call)
        {
            if (QueryAnalyzer.IsOrdering(call.Method))
            {
                return true;
            }

            if (IsLinq(call) &&
                call.Method.Name is
                    "Distinct" or
                    "GroupBy" or
                    "Concat" or
                    "Union" or
                    "Intersect" or
                    "Except")
            {
                return false;
            }

            source = call.Arguments[0];
        }

        return false;
    }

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

        if (IsLinq(call))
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

    /// <summary>
    /// Whether the rows come from the database, rather than from a list that was captured.
    /// </summary>
    static bool IsOfDatabase(Expression expression)
    {
        while (!typeof(IQueryable).IsAssignableFrom(expression.Type))
        {
            switch (expression)
            {
                // An operator, or EF.Property for a navigation
                case MethodCallExpression { Method.IsStatic: true, Arguments.Count: > 0 } call:
                    expression = call.Arguments[0];
                    continue;
                // A navigation, or the rows of a group join
                case MemberExpression { Expression: { } instance }:
                    expression = instance;
                    continue;
                case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs } unary:
                    expression = unary.Operand;
                    continue;
                // A row of the query, or a group of them
                case ParameterExpression:
                    return true;
                default:
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether the rows are those of a JSON mapped collection, which is read out of its parent's
    /// JSON document rather than joined, the same as for an Include.
    /// </summary>
    bool IsOfDocument(Expression expression)
    {
        while (expression is MethodCallExpression { Method.IsStatic: true, Arguments.Count: > 0 } call &&
               typeof(IEnumerable).IsAssignableFrom(call.Arguments[0].Type))
        {
            expression = call.Arguments[0];
        }

        return GetElementType(expression.Type) is { } elementType &&
               model.FindEntityType(elementType)?.IsMappedToJson() == true;
    }

    Configuration? GetConfiguration(Type elementType)
    {
        if (model.FindEntityType(elementType) == null)
        {
            return null;
        }

        if (Configuration.TryGet(elementType) is not { Clauses.Count: > 0 } configuration)
        {
            return null;
        }

        return configuration;
    }

    // Not cached. A query root is already IQueryable<T>, so the fast path below is a few type
    // comparisons, which is cheaper than a dictionary lookup and does not pin every type it
    // is handed for the life of the process.
    static Type? GetElementType(Type type)
    {
        if (type.IsGenericType)
        {
            var genericDef = type.GetGenericTypeDefinition();
            if (genericDef == typeof(IQueryable<>) ||
                genericDef == typeof(IOrderedQueryable<>) ||
                genericDef == typeof(IEnumerable<>))
            {
                return type.GetGenericArguments()[0];
            }
        }

        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType &&
                iface.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                return iface.GetGenericArguments()[0];
            }
        }

        return null;
    }

    static MethodCallExpression WithSource(MethodCallExpression call, Expression source)
    {
        if (ReferenceEquals(call.Arguments[0], source))
        {
            return call;
        }

        var arguments = call.Arguments.ToArray();
        arguments[0] = source;
        return call.Update(call.Object, arguments);
    }

    static Expression AppendOrdering(Expression source, Configuration configuration)
    {
        var result = source;
        var isQueryable = typeof(IQueryable).IsAssignableFrom(source.Type);

        foreach (var clause in configuration.Clauses)
        {
            if (isQueryable)
            {
                result = clause.AppendQueryableOrder(result);
            }
            else
            {
                result = clause.AppendEnumerableOrder(result);
            }
        }

        return result;
    }
}
