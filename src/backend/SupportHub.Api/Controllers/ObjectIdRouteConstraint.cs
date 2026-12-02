using System.Globalization;
using MongoDB.Bson;

namespace SupportHub.Api.Controllers;

/// <summary><c>{id:objectId}</c> — malformed ids return 404 instead of failing inside the Mongo serializer.</summary>
public sealed class ObjectIdRouteConstraint : IRouteConstraint
{
    public const string Name = "objectId";

    public bool Match(HttpContext? httpContext, IRouter? route, string routeKey, RouteValueDictionary values, RouteDirection routeDirection) =>
        values.TryGetValue(routeKey, out var value) && ObjectId.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out _);
}
