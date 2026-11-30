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
            IsOrdered(node.Arguments[0]) ||
            IsKeyLookup(node))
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
            if (ShouldOrderBefore(call) ||
                IsFilterOfReverse(call))
            {
                return WithSource(call, ApplyOrdering(call.Arguments[0], isLimited));
            }
        }

        // The result of a query is only ordered where it is a sequence of rows. A Single can
        // return a collection, which is the one row of the query rather than rows of it.
        if (!isLimited &&
            !typeof(IQueryable).IsAssignableFrom(query.Type))
        {
            return query;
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

        // The rows of a projection, and those it was filtered to, are in the order of the rows it
        // was made from. For a join those are the rows of its first source.
        if (isLimited &&
            query is MethodCallExpression projection &&
            (IsFilteredProjection(projection) ||
             IsJoin(projection)))
        {
            return WithSource(projection, ApplyOrdering(projection.Arguments[0], isLimited));
        }

        return query;
    }

    /// <summary>
    /// Throws for a limit that is explicitly ordered the same way the default ordering would order it.
    /// </summary>
    /// <remarks>
    /// For the query as it was written, before any default ordering has been added to it.
    /// </remarks>
    public void ValidateOrderings(Expression query) =>
        new OrderingValidator(this).Visit(query);

    sealed class OrderingValidator(RowLimitOrderingApplicator applicator) :
        ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (IsRowLimit(node) &&
                applicator.FindOrderingOfLimit(node.Arguments[0]) is { } ordering)
            {
                RedundantOrder.Validate(ordering);
            }

            return base.VisitMethodCall(node);
        }
    }

    /// <summary>
    /// The explicit ordering of the source of a limit, where it is in the place the default ordering
    /// would otherwise be applied.
    /// </summary>
    /// <remarks>
    /// An ordering anywhere else is not a repeat of the default one. Beneath a Select of another
    /// entity, for example, the default ordering that would be applied is that of the other entity.
    /// </remarks>
    Expression? FindOrderingOfLimit(Expression source)
    {
        while (source is MethodCallExpression call)
        {
            if (QueryAnalyzer.IsOrdering(call.Method))
            {
                return WhereDefaultApplies(call);
            }

            if (ShouldOrderBefore(call))
            {
                source = call.Arguments[0];
                continue;
            }

            if (!IsWhere(call))
            {
                return null;
            }

            // The default ordering goes after a filter of an entity that has one
            if (HasConfiguration(call))
            {
                return FindOrderingBeneathFilters(call);
            }

            // And beneath the projection any other filter is of
            if (!IsFilteredProjection(call))
            {
                return null;
            }

            source = call.Arguments[0];
        }

        return null;
    }

    Expression? FindOrderingBeneathFilters(MethodCallExpression filter)
    {
        var source = filter.Arguments[0];
        while (source is MethodCallExpression call)
        {
            if (QueryAnalyzer.IsOrdering(call.Method))
            {
                return WhereDefaultApplies(call);
            }

            if (!IsWhere(call) &&
                !IsTag(call))
            {
                return null;
            }

            source = call.Arguments[0];
        }

        return null;
    }

    // A list that was captured, and a document, are never given the default ordering, so an
    // explicit ordering of one does not repeat it
    Expression? WhereDefaultApplies(MethodCallExpression ordering)
    {
        if (!HasConfiguration(ordering) ||
            !IsOfDatabase(ordering) ||
            IsOfDocument(ordering))
        {
            return null;
        }

        return ordering;
    }

    bool HasConfiguration(Expression expression) =>
        GetElementType(expression.Type) is { } elementType &&
        GetConfiguration(elementType) != null;

    // Not any filter of something that is not an entity, since EF Core filters an entity as an object
    // when it gets the database values of one. An operator that only tags the query can be between
    // the filter and the projection.
    static bool IsFilteredProjection(MethodCallExpression call)
    {
        if (!IsWhere(call))
        {
            return false;
        }

        var source = call.Arguments[0];
        while (source is MethodCallExpression next)
        {
            if (IsSelect(next) ||
                IsJoin(next))
            {
                return true;
            }

            if (!IsWhere(next) &&
                !IsTag(next))
            {
                return false;
            }

            source = next.Arguments[0];
        }

        return false;
    }

    /// <summary>
    /// Whether a filter is of a Reverse that has not been given an ordering to reverse. The ordering
    /// has to go beneath the Reverse, since one after the filter would both leave the Reverse with
    /// nothing to reverse and undo it.
    /// </summary>
    static bool IsFilterOfReverse(MethodCallExpression call)
    {
        if (!IsWhere(call))
        {
            return false;
        }

        var source = call.Arguments[0];
        while (source is MethodCallExpression next)
        {
            if (IsLinq(next) &&
                next.Method.Name == "Reverse")
            {
                return true;
            }

            if (!IsWhere(next) &&
                !IsSelect(next) &&
                !IsTag(next))
            {
                return false;
            }

            source = next.Arguments[0];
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

    static bool IsWhere(MethodCallExpression call) =>
        IsLinq(call) &&
        call.Method.Name == "Where";

    static bool IsSelect(MethodCallExpression call) =>
        IsLinq(call) &&
        call.Method.Name == "Select";

    /// <summary>
    /// Operators that combine the rows of their first source with those of another, in the order of
    /// the first.
    /// </summary>
    static bool IsJoin(MethodCallExpression call) =>
        IsLinq(call) &&
        call.Method.Name is
            "Join" or
            "GroupJoin" or
            "LeftJoin" or
            "RightJoin" or
            "SelectMany";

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
    /// Whether a First has only the one row to choose from, since it is filtered to a primary key,
    /// the way Find is. Ordering it would be pointless work.
    /// </summary>
    /// <remarks>
    /// Only a First, since EF Core warns of a Skip or a Take that has no ordering, and cannot
    /// translate a Last that has none.
    /// </remarks>
    bool IsKeyLookup(MethodCallExpression limit)
    {
        if (limit.Method.Name is not ("First" or "FirstOrDefault"))
        {
            return false;
        }

        if (limit.Arguments.Count > 1 &&
            IsKeyPredicate(limit.Arguments[1]))
        {
            return true;
        }

        // A filter beneath it, through the operators that leave it at most the one row
        var source = limit.Arguments[0];
        while (source is MethodCallExpression call)
        {
            if (IsWhere(call))
            {
                if (IsKeyPredicate(call.Arguments[1]))
                {
                    return true;
                }
            }
            else if (!IsSelect(call) &&
                     !IsTag(call))
            {
                return false;
            }

            source = call.Arguments[0];
        }

        return false;
    }

    // Queryable methods take a quoted lambda, Enumerable methods take the lambda directly
    bool IsKeyPredicate(Expression argument)
    {
        if (argument is UnaryExpression
            {
                NodeType: ExpressionType.Quote,
                Operand: LambdaExpression quoted
            })
        {
            argument = quoted;
        }

        if (argument is not LambdaExpression { Parameters: [var parameter] } lambda)
        {
            return false;
        }

        var key = model.FindEntityType(parameter.Type)?.FindPrimaryKey();
        if (key == null)
        {
            return false;
        }

        var matched = new HashSet<string>();
        CollectKeyEqualities(lambda.Body, parameter, key, matched);
        return matched.Count == key.Properties.Count;
    }

    /// <summary>
    /// Collects the properties of the key that a predicate requires to equal something that is not
    /// of the row. Only through an And, since anything else can let other rows through.
    /// </summary>
    static void CollectKeyEqualities(Expression expression, ParameterExpression parameter, IKey key, HashSet<string> matched)
    {
        switch (expression)
        {
            case BinaryExpression { NodeType: ExpressionType.AndAlso } and:
                CollectKeyEqualities(and.Left, parameter, key, matched);
                CollectKeyEqualities(and.Right, parameter, key, matched);
                return;
            case BinaryExpression { NodeType: ExpressionType.Equal } equal:
                CollectKeyEquality(equal.Left, equal.Right, parameter, key, matched);
                return;
            // EF Core compares the values of a key that has no equality operator with object.Equals
            case MethodCallExpression { Method: { Name: "Equals", IsStatic: true }, Arguments: [var left, var right] } equals
                when equals.Method.DeclaringType == typeof(object):
                CollectKeyEquality(left, right, parameter, key, matched);
                return;
        }
    }

    static void CollectKeyEquality(Expression left, Expression right, ParameterExpression parameter, IKey key, HashSet<string> matched)
    {
        if (FindKeyProperty(left, parameter, key) is { } leftName &&
            !References(right, parameter))
        {
            matched.Add(leftName);
            return;
        }

        if (FindKeyProperty(right, parameter, key) is { } rightName &&
            !References(left, parameter))
        {
            matched.Add(rightName);
        }
    }

    // A property of the row is read as a member of it, or with EF.Property, which is how Find reads it
    static string? FindKeyProperty(Expression expression, ParameterExpression parameter, IKey key)
    {
        string? name = null;
        switch (WithoutConversions(expression))
        {
            case MemberExpression { Expression: { } instance } member
                when WithoutConversions(instance) == parameter:
                name = member.Member.Name;
                break;
            case MethodCallExpression { Method.Name: "Property", Arguments: [var instance, ConstantExpression { Value: string property }] } call
                when call.Method.DeclaringType == typeof(EF) &&
                     WithoutConversions(instance) == parameter:
                name = property;
                break;
        }

        if (name == null ||
            key.Properties.All(_ => _.Name != name))
        {
            return null;
        }

        return name;
    }

    static Expression WithoutConversions(Expression expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs } unary)
        {
            expression = unary.Operand;
        }

        return expression;
    }

    static bool References(Expression expression, ParameterExpression parameter)
    {
        var finder = new ParameterFinder(parameter);
        finder.Visit(expression);
        return finder.Found;
    }

    sealed class ParameterFinder(ParameterExpression parameter) :
        ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node == parameter)
            {
                Found = true;
            }

            return node;
        }
    }

    /// <summary>
    /// Operators the default ordering has to be applied beneath rather than after.
    /// </summary>
    /// <remarks>
    /// Select projects the entity away. Reverse reverses the ordering beneath it, so one after it
    /// would undo it. The rest are the operators that only tag the query.
    /// </remarks>
    static bool ShouldOrderBefore(MethodCallExpression call)
    {
        if (IsLinq(call))
        {
            return call.Method.Name is
                "Select" or
                "Reverse";
        }

        return IsTag(call);
    }

    /// <summary>
    /// Operators that pass the rows of their source through unchanged.
    /// </summary>
    /// <remarks>
    /// EF Core replaces ordering that sits outside an Include with key ordering. The rest only tag
    /// the query. The two that choose how collections are loaded are relational, so are declared
    /// apart from the others.
    /// </remarks>
    internal static bool IsTag(MethodCallExpression call)
    {
        var declaringType = call.Method.DeclaringType;
        var name = call.Method.Name;

        if (declaringType == typeof(EntityFrameworkQueryableExtensions))
        {
            return name is
                "Include" or
                "ThenInclude" or
                "AsTracking" or
                "AsNoTracking" or
                "AsNoTrackingWithIdentityResolution" or
                "IgnoreAutoIncludes" or
                "IgnoreQueryFilters" or
                "TagWith" or
                "TagWithCallSite";
        }

        if (declaringType == typeof(RelationalQueryableExtensions))
        {
            return name is
                "AsSingleQuery" or
                "AsSplitQuery";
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
