using System.Security.Cryptography;
using StoreManager.Core.Services;
using Xunit;

namespace StoreManager.Tests;

public class LicenseTests
{
    private static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private static readonly string Public = Key.ExportSubjectPublicKeyInfoPem();
    private static readonly string Machine = License.MachineCode("1234-abcd");
    private static readonly DateTime Now = new(2027, 1, 10, 12, 0, 0);

    [Fact]
    public void Machine_code_is_short_and_stable()
    {
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$", Machine);
        Assert.Equal(Machine, License.MachineCode(" 1234-ABCD "));
        Assert.NotEqual(Machine, License.MachineCode("outro"));
    }

    [Fact]
    public void Valid_key_until_expiry_then_blocks()
    {
        var key = License.Create(Key, "Açaí da Vila", Machine.ToLower(), new DateOnly(2027, 1, 12));
        var ok = License.Check(key, Public, Machine, Now);
        Assert.Equal(LicenseState.Valid, ok.State);
        Assert.Equal("Açaí da Vila", ok.Customer);
        Assert.Equal(2, ok.DaysLeft);
        Assert.True(ok.EndingSoon);
        Assert.Equal(LicenseState.Valid, License.Check(key, Public, Machine, new DateTime(2027, 1, 12, 23, 59, 0)).State);
        Assert.Equal(LicenseState.Expired, License.Check(key, Public, Machine, new DateTime(2027, 1, 13, 0, 1, 0)).State);
    }

    [Fact]
    public void Rejects_tampered_other_machine_and_clock_back()
    {
        var key = License.Create(Key, "Loja", Machine, new DateOnly(2027, 2, 1));
        Assert.Equal(LicenseState.Missing, License.Check(" ", Public, Machine, Now).State);
        Assert.Equal(LicenseState.Invalid, License.Check("SM1.abc", Public, Machine, Now).State);
        Assert.Equal(LicenseState.OtherMachine, License.Check(key, Public, License.MachineCode("x"), Now).State);
        Assert.Equal(LicenseState.ClockBack, License.Check(key, Public, Machine, Now, lastSeen: Now.AddDays(3)).State);

        // Trocar a data dentro do código invalida a assinatura.
        var parts = key.Split('.');
        var forged = License.Create(ECDsa.Create(ECCurve.NamedCurves.nistP256), "Loja", Machine, new DateOnly(2030, 1, 1)).Split('.');
        Assert.Equal(LicenseState.Invalid, License.Check($"SM1.{forged[1]}.{parts[2]}", Public, Machine, Now).State);
        Assert.Equal(LicenseState.Invalid, License.Check(string.Join('.', forged), Public, Machine, Now).State);
    }
}
