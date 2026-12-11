using PaymentSample.Core.Payments;
using System.Reflection;

namespace PaymentSample.UnitTests.Payments;

public sealed class PaymentLogEventsTests
{
    [Fact]
    public void PaymentLogEvents_DoesNotUseReservedValues()
    {
        var publicIntConsts = typeof(PaymentLogEvents)
           .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
           .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(int))
           .Select(f => new
           {
               Name = f.Name,
               Value = (int)f.GetRawConstantValue()!
           });

        foreach (var item in publicIntConsts)
        {
            Assert.All(PaymentLogEvents.ReservedValues, reservedValue =>
            {
                Assert.NotEqual(reservedValue, item.Value);
            });
        }
    }
}
