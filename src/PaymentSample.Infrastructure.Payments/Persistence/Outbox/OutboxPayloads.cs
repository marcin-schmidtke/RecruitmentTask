using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PaymentSample.Core.Payments.Settlements.Messages;

namespace PaymentSample.Infrastructure.Payments.Persistence.Outbox;

/// <summary>
/// The stored form of outbox messages: <c>payload</c> holds the fields a message type adds. The envelope declared by
/// <see cref="OutboxMessage"/> (message type, message id, order id, creation time) is stored in columns, so it is left
/// out of the payload, also where a type overrides it. A new message type needs no change here.
/// </summary>
internal static class OutboxPayloads
{
    /// <summary>
    /// camelCase property names, the JSON convention of .NET web applications.
    /// </summary>
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { LeaveOutEnvelope } },
    };

    public static string Serialize(OutboxMessage message) =>
        JsonSerializer.Serialize(message, message.GetType(), SerializerOptions);

    private static void LeaveOutEnvelope(JsonTypeInfo typeInfo)
    {
        if (!typeof(OutboxMessage).IsAssignableFrom(typeInfo.Type))
        {
            return;
        }

        for (var index = typeInfo.Properties.Count - 1; index >= 0; index--)
        {
            if (typeInfo.Properties[index].AttributeProvider is PropertyInfo property
                && property.GetMethod?.GetBaseDefinition().DeclaringType == typeof(OutboxMessage))
            {
                typeInfo.Properties.RemoveAt(index);
            }
        }
    }
}
