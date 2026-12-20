using StoreManager.Core.Data;

namespace StoreManager.Core.Services;

/// <summary>Cardápio de exemplo (açaí, pastéis e bebidas) para testar o app.</summary>
public static class DemoData
{
    public static void Seed(StoreService store)
    {
        if (store.GetProducts(includeInactive: true).Count > 0) return;
        var acai = store.SaveCategory(null, "Açaí");
        var pastel = store.SaveCategory(null, "Pastéis");
        var bebida = store.SaveCategory(null, "Bebidas");

        (string Name, string Desc, decimal Price, int Cat, bool Popular)[] items =
        [
            ("Açaí no copo 300 ml", "Com 2 complementos", 13m, acai.Id, true),
            ("Açaí no copo 500 ml", "Com 3 complementos", 18m, acai.Id, false),
            ("Açaí na tigela", "Tigela de 500 ml", 21m, acai.Id, false),
            ("Pastel de carne", "Massa crocante", 9m, pastel.Id, true),
            ("Pastel de queijo", "Muçarela", 8m, pastel.Id, false),
            ("Pastel de frango com catupiry", "Frango desfiado", 10m, pastel.Id, false),
            ("Caldo de cana 500 ml", "Gelado", 7m, bebida.Id, false),
            ("Refrigerante lata", "350 ml", 6m, bebida.Id, false),
            ("Água mineral", "500 ml", 3.5m, bebida.Id, false),
        ];
        foreach (var i in items)
            store.SaveProduct(null, i.Name, i.Desc, i.Price, i.Cat, i.Popular, true, null);
    }
}
