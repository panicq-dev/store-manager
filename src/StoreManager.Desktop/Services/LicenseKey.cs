namespace StoreManager.Desktop.Services;

/// <summary>
/// Chave PÚBLICA da licença (pode ficar no código). A chave privada fica só no computador do dono,
/// criada com a ferramenta tools/StoreManager.Licenca ("licenca chaves").
/// Vazia = licença desligada (versão de desenvolvimento).
/// </summary>
public static class LicenseKey
{
    public const string PublicKey = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEdqaEWQPBSgHFCG1gfBUCwj8v71qh
        yzMzuZGfFN+tlb/RvpAw4kiK8uIv1cSJ5IVjap5jda+02E3Vl77yo4VcQw==
        -----END PUBLIC KEY-----
        """;
}
