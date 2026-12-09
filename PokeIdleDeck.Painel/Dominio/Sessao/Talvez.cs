using System.Text.Json;
using System.Text.Json.Serialization;

namespace PokeIdleDeck.Painel.Dominio.Sessao;

public readonly record struct Talvez<T>(bool Definido, T? Valor)
{
    public static Talvez<T> De(T? valor) => new(true, valor);
}

internal sealed class ConversorTalvez : JsonConverterFactory
{
    public override bool CanConvert(Type tipo) => tipo.IsGenericType && tipo.GetGenericTypeDefinition() == typeof(Talvez<>);

    public override JsonConverter CreateConverter(Type tipo, JsonSerializerOptions opcoes) =>
        (JsonConverter)Activator.CreateInstance(typeof(ConversorTalvezDe<>).MakeGenericType(tipo.GetGenericArguments()[0]))!;

    private sealed class ConversorTalvezDe<T> : JsonConverter<Talvez<T>>
    {
        public override bool HandleNull => true;

        public override Talvez<T> Read(ref Utf8JsonReader leitor, Type tipo, JsonSerializerOptions opcoes) =>
            Talvez<T>.De(leitor.TokenType == JsonTokenType.Null ? default : JsonSerializer.Deserialize<T>(ref leitor, opcoes));

        public override void Write(Utf8JsonWriter escritor, Talvez<T> valor, JsonSerializerOptions opcoes) =>
            JsonSerializer.Serialize(escritor, valor.Valor, opcoes);
    }
}
