namespace StoreManager.Domain.Enums;

public enum UserRole
{
    Admin = 0,
    Gerente = 1,
    Caixa = 2,
    Atendente = 3,
    Cozinha = 4
}

public enum MeasureUnit
{
    Unidade = 0,
    Grama = 1,
    Quilograma = 2,
    Mililitro = 3,
    Litro = 4,
    Pacote = 5,
    Caixa = 6
}

public enum OrderType
{
    Balcao = 0,
    Mesa = 1,
    Delivery = 2,
    Retirada = 3
}

public enum OrderStatus
{
    Aberto = 0,
    EmPreparo = 1,
    Pronto = 2,
    SaiuParaEntrega = 3,
    Finalizado = 4,
    Cancelado = 5
}

public enum OrderItemStatus
{
    Pendente = 0,
    EmPreparo = 1,
    Pronto = 2,
    Entregue = 3,
    Cancelado = 4
}

public enum PaymentMethod
{
    Dinheiro = 0,
    Pix = 1,
    CartaoDebito = 2,
    CartaoCredito = 3,
    ValeRefeicao = 4,
    Fiado = 5,
    Outro = 6
}

public enum CashSessionStatus
{
    Aberto = 0,
    Fechado = 1
}

public enum CashMovementType
{
    Suprimento = 0,
    Sangria = 1
}

public enum StockMovementType
{
    Entrada = 0,
    Venda = 1,
    Ajuste = 2,
    Perda = 3,
    Estorno = 4,
    Producao = 5
}

public enum FinancialEntryType
{
    Receita = 0,
    Despesa = 1
}

public enum FinancialEntryStatus
{
    Pendente = 0,
    Pago = 1,
    Cancelado = 2
}

public enum PrintSector
{
    Nenhum = 0,
    Cozinha = 1,
    Bar = 2
}
