# Segurança da automação e envio real — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** liberar o envio real de comandos ao jogo no modo Automático, com um guardião único, pausa geral (botão + F8), recuo por falhas, cura pela automação do jogo e reconexão.

**Architecture:** um `Guardiao` (biblioteca, sem UI) decide, para cada escrita que passa pelo `Emissor`, se ela sai, vira simulação ou é segurada. O postador de simulação vira um postador real. A reconexão é um `VigiaReconexao` puro na biblioteca, chamado pelo vigia que já existe no `AccountPane`. A UI só troca o interruptor por um seletor de modo e mostra o estado.

**Tech Stack:** .NET 8, WinForms + WebView2, xUnit + `FakeTimeProvider`, JS injetado (`painel.js`).

**Spec:** `docs/superpowers/specs/2026-12-09-seguranca-automacao-design.md`

## Pré-requisito

A revisão visual do painel (BarraAbas, UiSwitch, Destaque etc.) está sem commit na `feature/deck-pessoal`. Ela precisa estar commitada antes da Task 1, para que cada task deste plano tenha um diff só seu. Não commitar sem o pedido do usuário: se ainda não houver commit, parar e pedir.

## Global Constraints

- Repositório `PokeIdleMulti`, branch `feature/deck-pessoal`.
- Testes: `dotnet test PokeIdleDeck.Painel.Tests/PokeIdleDeck.Painel.Tests.csproj` (baseline 806/806).
- Formato: `dotnet format --verify-no-changes` limpo; arquivos com fim de linha LF.
- Sem comentários no código; textos de UI e de log em pt-BR; nada de nick nos logs.
- Commits só quando o usuário pedir; mensagens em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Pausa: 30 min (`DuracaoPausaMs = 1_800_000`). Recuo: 5 falhas seguidas. Cura: limiar padrão 50%, revive padrão ligado, reenvio no máximo a cada 60 s, "sem poção" após 60 s com estoque zero. Reconexão: queda de 90 s, esperas 1, 2, 5 e 10 min (fica em 10), "outro aparelho" espera 5 min e retoma uma vez.
- Nada neste bloco compra com Coins ou Gemas.
- Preferências sem `modo` (vindas da extensão): `ligada: true` → Recomendar; senão Manual. Nunca Automático sem `modo` explícito.

## Review Focus

1. Uma escrita com origem desconhecida (módulo novo esquecido no mapa) deve ser segurada como "ação desligada", nunca enviada. Teste na Task 2.
2. Depois de trocar de conta no painel (`ReiniciarAutomacao`), a pausa geral continua valendo para a conta nova. Teste na Task 3.
3. Muitos tiques segurados pela mesma razão não podem encher o histórico de 20 linhas nem o log. Teste na Task 3.
4. Uma viagem pedida pelo usuário em Manual não pode ser cancelada pelo tique. Teste na Task 3.
5. Um `auto.set` da cura não pode apagar a configuração de bolas que o Auto Ball Dex ou o Top Catch fizeram. Teste na Task 4.

---

### Task 1: Modo nas preferências

**Files:**
- Modify: `PokeIdleDeck.Painel/Automacao/PreferenciasAutomacao.cs`
- Modify: `PokeIdleDeck.Painel/Apresentacao/VistaAutomacao.cs` (o `"ligada" =>` do `Alternar` passa a chamar `DefinirModo(p, valor ? Recomendar : Manual)`; entra `DefinirModo`)
- Modify: todos os `with { Ligada = … }` fora de `Reposicao`/`Rotacao` (26 ocorrências, a maioria em testes e uma em `PokeIdleMulti/DeckForm.Painel.cs:519`)
- Test: `PokeIdleDeck.Painel.Tests/Automacao/PreferenciasAutomacaoTests.cs`

**Interfaces:**
- Produces:
  - `public enum ModoAutomacao { Manual, Recomendar, Automatico }`
  - `public sealed record PreferenciasCura(bool Ligada, int HpLimiarPct, bool Revive)`, com `HpLimiarPct` de 5 a 95 e padrão `(false, 50, true)`.
  - `PreferenciasAutomacao`:
    - o primeiro parâmetro posicional passa a ser `ModoAutomacao Modo`;
    - entram dois parâmetros finais, `PreferenciasCura Cura` e `bool AutomaticoConfirmado`;
    - `public bool Ligada => Modo != ModoAutomacao.Manual;` vira propriedade calculada;
    - `Padrao` fica com `Modo = Manual`.
  - JSON:
    - grava `"modo": "manual"|"recomendar"|"automatico"`;
    - grava também `"ligada"`, para a extensão continuar lendo;
    - grava `"cura": { "ligada", "hpLimiarPct", "revive" }` e `"automaticoConfirmado"`.
  - `VistaAutomacao.DefinirModo(PreferenciasAutomacao p, ModoAutomacao modo) -> PreferenciasAutomacao`

- [ ] **Step 1: Escrever os testes**

```csharp
[Theory]
[InlineData("{\"ligada\":true}", ModoAutomacao.Recomendar)]
[InlineData("{\"ligada\":false}", ModoAutomacao.Manual)]
[InlineData("{}", ModoAutomacao.Manual)]
[InlineData("{\"ligada\":true,\"modo\":\"automatico\"}", ModoAutomacao.Automatico)]
[InlineData("{\"ligada\":true,\"modo\":\"xyz\"}", ModoAutomacao.Recomendar)]
[InlineData("{\"modo\":\"manual\",\"ligada\":true}", ModoAutomacao.Manual)]
public void Modo_vem_do_campo_modo_ou_deriva_de_ligada_sem_nunca_virar_automatico(string json, ModoAutomacao esperado) =>
    Assert.Equal(esperado, PreferenciasAutomacao.Ler(JsonNode.Parse(json)).Modo);

[Fact]
public void Modo_cura_e_confirmacao_fazem_ida_e_volta_e_gravam_ligada()
{
    var p = PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Cura = new PreferenciasCura(true, 40, false), AutomaticoConfirmado = true };
    var json = p.ParaJson();
    Assert.True(json["ligada"]!.GetValue<bool>());
    Assert.Equal("automatico", json["modo"]!.GetValue<string>());
    Assert.Equal(json.ToJsonString(), PreferenciasAutomacao.Ler(json).ParaJson().ToJsonString());
}

[Theory]
[InlineData(2, 5)]
[InlineData(99, 95)]
public void Limiar_da_cura_fica_entre_5_e_95(int lido, int esperado) =>
    Assert.Equal(esperado, PreferenciasAutomacao.Ler(JsonNode.Parse($"{{\"cura\":{{\"hpLimiarPct\":{lido}}}}}")).Cura.HpLimiarPct);
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `dotnet test PokeIdleDeck.Painel.Tests/PokeIdleDeck.Painel.Tests.csproj --filter PreferenciasAutomacaoTests`
Expected: erro de compilação, porque `ModoAutomacao` e `Cura` não existem.

- [ ] **Step 3: Implementar a mudança nas preferências e trocar os `with { Ligada = … }`**
  - Nos testes, `Ligada = true` vira `Modo = ModoAutomacao.Recomendar`.
  - O self-test usa `Modo = ModoAutomacao.Recomendar` por ora; a Task 8 muda isso.
  - O limiar fora da faixa é limitado, não descartado.

- [ ] **Step 4: Rodar a suíte inteira**

Run: `dotnet test PokeIdleDeck.Painel.Tests/PokeIdleDeck.Painel.Tests.csproj`
Expected: tudo verde. A aba ainda usa a chave "ligada", que a Task 7 remove; até lá ela mapeia para `DefinirModo(p, valor ? Recomendar : Manual)`.

- [ ] **Step 5: Commit** (só com o pedido do usuário) `feat: modos Manual, Recomendar e Automático nas preferências`

---

### Task 2: Guardião

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/Guardiao.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/GuardiaoTests.cs`

**Interfaces:**
- Consumes: `PreferenciasAutomacao.Modo` e `Cura` (Task 1); `Comandos.DeLeitura`; `MotivoRecusa`.
- Produces:
  - `public enum RazaoBloqueio { Simulado, Pausado, SemConexao, NaTorre, AcaoDesligada }`
  - `public sealed record DecisaoGuardiao(bool Liberado, RazaoBloqueio? Razao)` com `public string? Motivo`, nesta ordem de razões:
    - `"simulado"`;
    - `"pausado até HH:mm"` (horário local de `PausaAte`);
    - `"sem conexão"`;
    - `"na Torre"`;
    - `"ação desligada"`.
  - `public static class OrigensAutomacao`, com as constantes:
    - `Usuario = "usuario"`, `Viagem = "viagem"`, `Rotacao = "rotacao"`, `Farm = "farm"`, `TopCatch = "top-catch"`;
    - `Caidos = "caidos"`, `AutoBallDex = "auto-ball-dex"`, `Reposicao = "reposicao"`, `MelhorAtivo = "melhor-ativo"`, `Cura = "cura"`.
  - `public static bool AcaoLigada(PreferenciasAutomacao p, string origem)`, com este mapa:

    | Origem | Liga quando |
    |---|---|
    | viagem | `p.Viagem` |
    | rotacao | `p.Rotacao.Ligada` |
    | farm | `p.Farm.Ligado` |
    | top-catch | `p.TopCatch.Ligado` |
    | caidos | `p.AutoBallDex \|\| p.BolaSemParar` |
    | auto-ball-dex | `p.AutoBallDex` |
    | reposicao | `p.Reposicao.Ligada` |
    | melhor-ativo | `p.MelhorAtivo` |
    | cura | `p.Cura.Ligada` |
    | qualquer outra | `false` |

  - `public sealed class Guardiao`
    - Construtor: `Guardiao(Func<PreferenciasAutomacao> preferencias, Func<bool> conectado, Func<bool> naTorre, Func<long?> pausaAte, Func<long> agora)`
    - `public const int FalhasParaRecuar = 5;`
    - `public DecisaoGuardiao Avaliar(Comando comando, string origem)`
    - `public bool RegistrarResultado(bool enviado, MotivoRecusa? recusa)` devolve `true` na 5ª falha seguida e zera a contagem.

**Ordem do `Avaliar`.** A primeira razão que se aplica decide:
- Leitura sai sempre: `Liberado`.
- Origem `usuario`: só as razões de conexão e Torre se aplicam.
  1. Sem conexão → `SemConexao`.
  2. Na Torre → `NaTorre`.
  3. Senão → `Liberado`.
- Qualquer outra origem:
  1. Modo diferente de Automático → `Simulado`.
  2. Pausa no futuro → `Pausado`.
  3. Sem conexão → `SemConexao`.
  4. Na Torre e a origem não é `caidos` → `NaTorre`.
  5. `!AcaoLigada` → `AcaoDesligada`.
  6. Senão → `Liberado`.

**Contagem do `RegistrarResultado`:**
- Se `enviado` é verdadeiro, zera a contagem.
- `Invalido`, `Erro` e `Timeout` somam 1.
- `Limite` e `SemConexao` não mudam a contagem.

- [ ] **Step 1: Escrever os testes.** Cada um com um `Guardiao` montado com lambdas mutáveis.

```csharp
[Fact] public void Leitura_sai_mesmo_em_manual_e_pausado()
[Fact] public void Recomendar_simula_escrita()
[Fact] public void Automatico_com_acao_ligada_libera()
[Fact] public void Pausa_no_futuro_segura_e_no_passado_libera()
[Fact] public void Sem_conexao_segura()
[Fact] public void Torre_segura_menos_os_caidos()
[Fact] public void Origem_desconhecida_e_segurada_como_acao_desligada()   // Review Focus 1: origem "mercado" com shop.buy
[Fact] public void Viagem_da_rotacao_vale_pelo_interruptor_da_rotacao()   // Viagem=true, Rotacao.Ligada=false → AcaoDesligada
[Fact] public void Usuario_ignora_modo_pausa_e_acao_mas_nao_conexao_nem_torre()
[Fact] public void Recua_na_quinta_falha_seguida_e_zera()                 // 4×Erro → false; 5ª Timeout → true; próxima Erro → false
[Fact] public void Sucesso_zera_e_limite_ou_sem_conexao_nao_contam()      // 4×Erro, Limite, SemConexao, Erro → true; 4×Erro, enviado, Erro → false
```

As asserções comparam `Avaliar(...).Razao` com o `RazaoBloqueio` esperado e o retorno de `RegistrarResultado`.

- [ ] **Step 2: Rodar e ver falhar**. Run: `dotnet test … --filter GuardiaoTests`. Expected: erro de compilação.
- [ ] **Step 3: Implementar `Guardiao.cs`**.
- [ ] **Step 4: Rodar**. Expected: `GuardiaoTests` verde.
- [ ] **Step 5: Commit** (só com o pedido do usuário) `feat: guardião dos comandos de escrita`

---

### Task 3: Emissor e ServicoAutomacao com o guardião

**Files:**
- Modify: `PokeIdleDeck.Painel/Automacao/Emissor.cs`, `ServicoAutomacao.cs`, `Viagem.cs`
- Modify: `PokeIdleDeck.Painel/Conta/AplicacaoConta.Automacao.cs`
- Test: `EmissorTests.cs`, `ServicoAutomacaoTests.cs`, `ViagemRotacaoTests.cs` e uma `AplicacaoConta…Tests` de pausa

**Interfaces:**
- Consumes: `Guardiao`, `OrigensAutomacao`, `RazaoBloqueio` (Task 2).
- Produces:
  - `SituacaoComando` ganha o valor `Segurado`.
  - `Emissor(Postar postar, Guardiao guardiao, Func<long> agora, ILogPainel log, int primeiroId = 1)`
  - Comportamento do `Emissor.Enviar(Comando? c, string origem) -> bool`:
    - Em `Manual` e origem diferente de `usuario`, devolve `false` sem registrar (como hoje).
    - `Simulado` registra e devolve `true` (como hoje).
    - Qualquer outra razão registra `Segurado` com `Motivo = decisao.Motivo` e devolve `false`.
    - Se a linha do topo tem o mesmo `T`, `Resumo`, `Origem`, `Segurado` e motivo, só atualiza o `Em`, sem id novo e sem log novo.
  - `Emissor.AoResultado(int id, bool enviado, MotivoRecusa? recusa)`. Antes era `string? motivo`.
    - O `Motivo` gravado é `recusa?.ToString().ToLowerInvariant()`.
    - Só registros de escrita `Enviado` chamam `guardiao.RegistrarResultado`.
    - Ao recuar, dispara `public event Action<MotivoRecusa>? Recuou`.
  - `DependenciasAutomacao` ganha parâmetros opcionais no fim:
    - `Func<bool>? Conectado = null`, que nulo vale `true`;
    - `Func<long?>? PausaAte = null`;
    - `Action<ModoAutomacao, string>? MudarModo = null`;
    - `Func<long, InfoItem?>? InfoItem = null`, usado pela Task 4.
  - `public sealed record InfoItem(string? Categoria, double? Preco)`, em `ServicoAutomacao.cs`.
  - `Viagem.Iniciar(string alvo, string dono = OrigensAutomacao.Viagem)`. O dono vira a origem do `hunt.select`.
    - `StatusViagem` ganha `string Dono = OrigensAutomacao.Viagem` no fim.
    - A Rotação, o Farm e o Top Catch passam `rotacao`, `farm` e `top-catch`.
  - `ServicoAutomacao.Viajar(slug)` exige só `p.Viagem`, sem `p.Ligada`, mais Torre e jogador. Inicia com dono `usuario`.
  - `ServicoAutomacao.Tique` com `p.Modo == Manual`:
    - se há viagem do `usuario`, roda só `_viagem.Tique`;
    - senão, `Pausar` como hoje.
  - Texto do aviso de recuo:
    - Formato: `$"Voltei para Recomendar depois de 5 comandos recusados seguidos; o último motivo foi {texto}."`
    - `texto`: `Invalido` → "comando inválido", `Erro` → "erro ao enviar", `Timeout` → "sem resposta da página".
    - Ao recuar, `ServicoAutomacao` chama `d.MudarModo(Recomendar, aviso)`.
  - `ModeloAutomacao` ganha `ModoAutomacao Modo, long? PausaAte, string? Aviso` (aviso vem de `AplicacaoConta`; ver abaixo).
  - Pausa na `AplicacaoConta`:
    - Campos `_pausaAte` (long?) e `_avisoAutomacao` (string?), que sobrevivem a `ReiniciarAutomacao`.
    - `public void PausarAutomacao(long ateMs)` e `public void RetomarAutomacao()`.
    - Os dois logam Info "Automação pausada" e "Automação retomada", com o fim da pausa.
  - `MudarModo` na `AplicacaoConta`:
    - grava `p with { Modo = modo }`;
    - guarda o aviso em `_avisoAutomacao`;
    - loga Warn com o aviso.
  - O aviso some quando o usuário escolhe um modo de novo, em `SalvarPreferenciasAutomacao` com o modo mudado.

- [ ] **Step 1: Escrever os testes**
  - `EmissorTests`: adaptar os atuais ao construtor novo, montando um `Guardiao` permissivo num helper em `FakesAutomacao.cs`. Novos:
    - `Escrita_segurada_vira_Segurado_com_motivo_e_devolve_false`
    - `Seguradas_iguais_seguidas_ocupam_uma_linha_so`: 50 chamadas iguais geram 1 registro e 1 linha de log Info (Review Focus 3).
    - `Cinco_falhas_de_escrita_disparam_Recuou_e_leituras_nao_contam`
  - `ViagemRotacaoTests`: `Hunt_select_da_rotacao_sai_com_origem_rotacao`.
  - `ServicoAutomacaoTests`:
    - `Viajar_do_usuario_funciona_em_manual_e_o_tique_nao_cancela`: Modo Manual, `Viajar("a")` devolve true, dois `Tique()` e a viagem continua com tentativas (Review Focus 4).
    - `Recuo_chama_MudarModo_com_o_aviso`
  - Teste de pausa da `AplicacaoConta`:
    - `Pausa_sobrevive_a_troca_de_conta`: `PausarAutomacao(agora+1000)`, depois o caminho que chama `ReiniciarAutomacao`, e o `Modelo().PausaAte` continua (Review Focus 2).
    - Usar o fixture de `AplicacaoConta` que os testes de conta já usam.
- [ ] **Step 2: Rodar e ver falhar**. Run: `dotnet test … --filter "EmissorTests|ServicoAutomacaoTests|ViagemRotacaoTests|AplicacaoConta"`. Expected: erros de compilação e falhas dos testes novos.
- [ ] **Step 3: Implementar**. O evento `Resultado` do `PostadorSimulacao` já passa a ser `(int id, bool enviado, MotivoRecusa? recusa)` aqui, e o `ServicoConta` repassa a recusa a `Automacao.AoResultado`; `ServicoAutomacao.AoResultado` ganha a mesma assinatura. Os `ServicoAutomacao` montados em `AplicacaoConta.CriarAutomacao` recebem:
  - `PausaAte = () => _pausaAte`;
  - `MudarModo` = o método acima;
  - `Conectado`, que fica `() => true` até a Task 5.
- [ ] **Step 4: Rodar a suíte inteira**. Expected: verde.
- [ ] **Step 5: Commit** (só com o pedido do usuário) `feat: emissor passa pelo guardião, pausa e recuo por falhas`

---

### Task 4: Cura pela automação do jogo

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/Cura.cs`
- Modify: `ServicoAutomacao.cs`: chama `Cura.Tique` depois da Reposição, só fora da Torre. Monta `Cura` com `d.InfoItem`.
- Modify: `AplicacaoConta.Automacao.cs`: passa `InfoItem = id => …`. A categoria e o preço vêm de `_estado.ItensJogo`, com `_itens.Obter(id)` como reserva, igual ao `PrecoAutomacao`.
- Test: `PokeIdleDeck.Painel.Tests/Automacao/CuraTests.cs`

**Interfaces:**
- Consumes: `PreferenciasCura` (Task 1); `InfoItem`, `MudarModo` e `OrigensAutomacao.Cura` (Tasks 2 e 3); `AutoBallDex.PacoteAutoSet(AutomacaoJogo)`; `Jogador.Automacao`, `Jogador.Itens`.
- Produces:
  - `public sealed class Cura`
    - Construtor: `Cura(IContextoAutomacao ctx, Func<PreferenciasAutomacao> preferencias, Func<long, InfoItem?> item, Action<string> recuar)`
    - `public const long IntervaloMs = 60_000;` e `public const long SemPocaoMs = 60_000;`
    - `public static IReadOnlyList<long> Ids(Jogador j, string categoria, Func<long, InfoItem?> item)`
      - Pega os ids de `j.Itens` com quantidade > 0 e `Categoria == categoria` (`"heal"` ou `"revive"`).
      - Ordena por `Preco`; quem não tem preço vai por último; empate desempata pelo id.
    - `public static AutomacaoJogo Desejada(AutomacaoJogo atual, Jogador j, PreferenciasCura c, Func<long, InfoItem?> item)`
      - Parte de `atual` e muda só estes campos:
        - `AutoPotion = true`, `PotionIds = Ids(heal)`, `HpLimiar = c.HpLimiarPct / 100.0`, `AutoVoltarHunt = true`;
        - `AutoRevive = c.Revive`, `ReviveIds = c.Revive ? Ids(revive) : atual.ReviveIds`.
      - Os campos de bola não mudam.
    - `public void Tique()`. Só age com `Modo == Automatico`, `Cura.Ligada` e jogador presente.
      - **Reenvio:** se `Desejada` difere de `j.Automacao` nos campos acima (listas comparadas por sequência; `HpLimiar` com tolerância de 0,001) e já passaram `IntervaloMs` desde o último envio, envia `PacoteAutoSet(desejada)` com origem `cura`.
      - **Sem poção:** se `Ids(heal)` está vazio, marca `_semPocaoDesde`.
        - Recua na hora se a Reposição está desligada ou não tem regra para item `heal`.
        - Senão, recua quando passam `SemPocaoMs` ainda sem poção.
        - Para recuar, chama `recuar("Voltei para Recomendar: sem poção e sem conseguir comprar.")` uma vez e zera o marcador.
        - Com poção de volta, zera o marcador.

- [ ] **Step 1: Escrever os testes**
  - `Ids_ordena_pela_mais_barata_e_ignora_estoque_zero_e_outras_categorias`
  - `Desejada_muda_so_os_campos_de_cura_e_preserva_as_bolas` (Review Focus 5): `atual` com `AutoBallAteCapturar = true` e `BallIds = [4]`; esses dois saem iguais.
  - `Tique_envia_auto_set_quando_diverge_e_nao_repete_antes_de_60s`
  - `Tique_nao_envia_quando_o_jogo_ja_esta_igual`
  - `Tique_nao_age_fora_do_automatico_ou_com_a_cura_desligada`
  - `Sem_pocao_e_reposicao_desligada_recua_na_hora`
  - `Sem_pocao_com_reposicao_espera_60s_e_recua_uma_vez`
  - `Pocao_de_volta_zera_a_espera`
  - Usar os fakes de `FakesAutomacao.cs` (contexto, jogador e relógio).
- [ ] **Step 2: Rodar e ver falhar**. Run: `dotnet test … --filter CuraTests`. Expected: erro de compilação.
- [ ] **Step 3: Implementar**.
- [ ] **Step 4: Rodar a suíte inteira**. Expected: verde.
- [ ] **Step 5: Commit** (só com o pedido do usuário) `feat: cuidar do HP pela automação do jogo`

---

### Task 5: Postador real e estado da conexão

**Files:**
- Rename/Modify: `PokeIdleDeck.Painel/Automacao/PostadorSimulacao.cs` → `PostadorJogo.cs`
- Modify: `PokeIdleDeck.Painel/Conta/ServicoConta.cs`, `AplicacaoConta.Automacao.cs`
- Modify: `PokeIdleMulti/painel.js`
- Modify: `PokeIdleMulti/DeckForm.Painel.cs`: o self-test usa `EnviarLeituraAsync`.
- Test: `PokeIdleDeck.Painel.Tests/Conta/ServicoConta…Tests.cs` e os testes do postador

**Interfaces:**
- Consumes: `Emissor.AoResultado(int, bool, MotivoRecusa?)` (Task 3).
- Produces:
  - `PostadorJogo(Func<Comando, Task<ResultadoComando>> enviar, Action<Action> noLaco, ILogPainel log)`.
    - `Postar(int id, Comando c) -> SituacaoComando`: envia qualquer comando e devolve `Enviado`.
    - Eventos `Resultado(int id, bool enviado, MotivoRecusa? recusa)` (da Task 3) e `ResultadoPorTipo`, ambos inalterados.
    - Quem decide o que sai é o guardião, não o postador.
  - `ServicoConta`:
    - `EnviarAsync` passa a ser `private`.
    - Novo `public Task<ResultadoComando> EnviarLeituraAsync(Comando? c)` devolve `Invalido` para qualquer `T` fora de `Comandos.DeLeitura`.
    - `public void PausarAutomacao(DateTimeOffset ate)` e `public void RetomarAutomacao()`, via `NoLaco`.
    - Lê a mensagem `painel:{"tipo":"conexao","dados":{"aberta":bool}}` (novo prefixo `PrefixoConexao`, tratado antes da fila, como o resultado) e guarda em `volatile bool _socketAberto`.
    - O `Conectado` da automação vira `() => _socketAberto && _estadoRecebeuWelcome`. Passa por um setter na `AplicacaoConta`: `DefinirConexao(Func<bool>)`, chamado no construtor.
  - `painel.js`:
    - em `acompanhar(ws)`, publica `conexao` com `{ aberta: true }` no `open` e `{ aberta: false }` no `close` e no `error`;
    - o `diagnostico` inclui `conectado: socket?.readyState === 1`.

- [ ] **Step 1: Escrever os testes**
  - `EnviarLeituraAsync_recusa_escrita_como_invalido` (`HuntSelect`).
  - `Conexao_da_pagina_libera_e_bloqueia_a_automacao`. Etapas:
    - montar o `ServicoConta` com uma página falsa (o padrão dos testes de conta existentes);
    - receber welcome e `conexao` com `aberta: true`;
    - pôr em Automático com Viagem ligada e chamar `Viajar`;
    - conferir que a página recebeu o envelope `hunt.select`;
    - receber `aberta: false`, `Viajar` de novo e conferir que nada novo foi postado e que o histórico mostra `Segurado` "sem conexão".
  - `Postador_real_envia_escrita_e_repassa_a_recusa`.
- [ ] **Step 2: Rodar e ver falhar**. Run: `dotnet test … --filter "ServicoConta|Postador"`. Expected: falha ou erro de compilação.
- [ ] **Step 3: Implementar**. Trocar o self-test (`DeckForm.Painel.cs:304,308,332`) para `EnviarLeituraAsync`.
- [ ] **Step 4: Rodar a suíte inteira e compilar o app**. Run: `dotnet build PokeIdleMulti/PokeIdleMulti.csproj` e os testes. Expected: build sem erros, testes verdes.
- [ ] **Step 5: Commit** (só com o pedido do usuário) `feat: envio real ao jogo e estado da conexão`

---

### Task 6: Vigia de reconexão

**Files:**
- Create: `PokeIdleDeck.Painel/Conta/VigiaReconexao.cs`
- Modify: `PokeIdleMulti/AccountPane.cs` (`CheckGameOpenAsync` e o cabeçalho), `PokeIdleMulti/DeckConfig.cs`
- Test: `PokeIdleDeck.Painel.Tests/Conta/VigiaReconexaoTests.cs`

**Interfaces:**
- Produces:
  - `public enum AcaoVigia { Nada, Recarregar }` e `public sealed record DecisaoVigia(AcaoVigia Acao, string? Status)`.
  - `public sealed class VigiaReconexao`
    - Constantes:
      - `QuedaMinima = 90 s`;
      - `Esperas = [1, 2, 5, 10] min`;
      - `EsperaOutroAparelho = 5 min`.
    - `public bool Ligado { get; set; } = true;` e `public bool AguardandoClique { get; }`.
    - `public DecisaoVigia Avaliar(string estado, DateTimeOffset agora)`, onde `estado` é o texto do `OpenScript`.
    - `public void Retomar()`: zera tudo, inclusive a retomada única do "outro aparelho".
  - O que `Avaliar` faz com cada estado:
    - **`"jogo"`:** marca que já conectou e zera queda e tentativas. Devolve `Nada` e `null`.
    - **`"aberta em outro lugar"`:**
      - Se ainda não retomou: marca o início, espera 5 min e então devolve `Recarregar` e conta a retomada. Durante a espera, o status é `"aberta em outro aparelho · retomo em N min"`, com N arredondado para cima e no mínimo 1.
      - Se já retomou uma vez: `AguardandoClique = true`, devolve `Nada` e `"aberta em outro aparelho"`.
    - **Começa com `"aviso do jogo"`:** `Nada`, `null`.
    - **Qualquer outro estado,** com `Ligado` e já tendo conectado:
      - A queda começa a contar no primeiro tique em que o estado não é `"jogo"`.
      - Depois de `QuedaMinima`, devolve `Recarregar` quando chega a hora da próxima tentativa. A espera seguinte é `Esperas[min(n, 3)]`.
      - Enquanto espera, o status é `"reconectando em N min"`.
    - **Desligado ou nunca conectado:** `Nada`, `null`.
  - `DeckConfig.ReconectarSozinho { get; set; } = true`.
  - `AccountPane`:
    - `public bool ReconnectOn { get; set; }` repassa para `_vigia.Ligado`.
    - Em `CheckGameOpenAsync`, quando `_openSince is null` e `_status == Ok`, roda o `OpenScript` e passa o estado ao `_vigia`. Também passa ao `_vigia` o estado lido no ramo atual (para ele ver o `"jogo"`).
    - `Recarregar` → `Note(status)` e `Reload()`. Um status não nulo vai para o `Note` só quando muda.
    - Um `ToolStripButton` "Retomar sessão" no cabeçalho fica visível com `AguardandoClique`. O clique chama `_vigia.Retomar()` e `Reload()`.

- [ ] **Step 1: Escrever os testes** (tempos explícitos com `DateTimeOffset`)
  - `Sem_ter_conectado_nunca_recarrega`
  - `Queda_so_recarrega_depois_de_90s`
  - `Esperas_crescem_1_2_5_10_e_ficam_em_10`
  - `Voltar_ao_jogo_zera_as_tentativas`
  - `Outro_aparelho_espera_5min_e_retoma_uma_vez_so`
  - `Outro_aparelho_de_novo_aguarda_o_clique_e_Retomar_libera`
  - `Aviso_do_jogo_nunca_recarrega`
  - `Desligado_nao_recarrega`
- [ ] **Step 2: Rodar e ver falhar**. Run: `dotnet test … --filter VigiaReconexaoTests`. Expected: erro de compilação.
- [ ] **Step 3: Implementar o `VigiaReconexao` e a integração no `AccountPane` e no `DeckConfig`**.
  - O `DeckForm` copia `_config.ReconectarSozinho` para cada pane ao criar e ao mudar a opção (Task 7).
  - O texto antigo "o deck não recarrega" passa a valer só para o "aviso do jogo".
- [ ] **Step 4: Rodar a suíte inteira e compilar o app**. Expected: verde, build sem erros.
- [ ] **Step 5: Commit** (só com o pedido do usuário) `feat: reconexão automática das contas`

---

### Task 7: Interface — modos, estado, cura, pausa geral e opção de reconexão

**Files:**
- Modify: `PokeIdleDeck.Painel/Apresentacao/VistaAutomacao.cs`, `VistaSessao.cs` (`Faixa`) e `VistaOpcoes.cs`
- Modify: `PokeIdleMulti/Painel/AbaAutomacao.cs`, `AbaOpcoes.cs`, `PokeIdleMulti/PainelLateral.cs`, `PokeIdleMulti/DeckForm.cs` e `DeckForm.Painel.cs`
- Test: `VistaAutomacaoTests.cs`, `VistaSessaoTests.cs` (ou onde `Faixa` é testada) e `VistaOpcoesTests.cs`

**Interfaces:**
- Consumes: `ModeloAutomacao.Modo/PausaAte/Aviso`, `RazaoBloqueio`, `SituacaoComando.Segurado` (Task 3); `PreferenciasCura` (Task 1); `ServicoConta.PausarAutomacao/RetomarAutomacao` (Task 5); `AccountPane.ReconnectOn`, `DeckConfig.ReconectarSozinho` (Task 6).
- Produces (textos fixos):
  - `VistaAutomacao.Modos`: `[(Manual, "Manual"), (Recomendar, "Recomendar"), (Automatico, "Automático")]`.
  - `VistaAutomacao.TextoModo(ModoAutomacao)` substitui `TextoSimulacao`:
    - Manual: "Manual: o Deck não decide nada."
    - Recomendar: "Recomendar: a automação decide e registra, mas nada é enviado ao jogo."
    - Automático: "Automático: as ações marcadas abaixo são enviadas ao jogo, no máximo uma por segundo de cada tipo."
  - `VistaAutomacao.TextoConfirmarAutomatico`: "No Automático o Deck envia ao jogo, de verdade, as ações marcadas nesta aba. Para parar tudo na hora, use F8 ou o botão ⏸ Pausar tudo."
  - `VistaAutomacao.TextoPausa(long? pausaAte, long agora) -> string?`: `"Pausado · volta em N min"`, com N arredondado para cima; null sem pausa ou com a pausa vencida.
  - A situação `Segurado` aparece na lista como `$"segurado: {Motivo}"`, e conta como `Recusado = true` na `LinhaComando`, para ganhar a cor de aviso.
  - Seção "Cura":
    - `UiSwitch` "Cuidar do HP pela automação do jogo";
    - `UiStepper` "Usar poção abaixo de (%)" (5–95);
    - `UiSwitch` "Reviver sozinho".
  - Faixa: o item `("Automação", "Automático" | "Recomendar" | "Pausado")` aparece quando o modo não é Manual. "Pausado" ganha de qualquer modo.
  - `VistaOpcoes.TextoReconectar`: "Reconectar sozinho (todas as contas)", e a dica `VistaOpcoes.DicaReconectar`: "Se o jogo cair, recarrega a conta após 90 s e tenta de novo em 1, 2, 5 e 10 min. Se a conta for aberta em outro aparelho, retoma uma vez depois de 5 min."
  - Pausa geral no `DeckForm`:
    - **Botão `_pausaButton`** no `_bar`, ao lado do ULTRA:
      - parado, mostra "⏸ Pausar tudo";
      - pausado, mostra "▶ Retomar · N min", atualizado no relógio de 1 s.
    - **F8** no `OnKeyDown`, pelo mesmo caminho do F11. Conferir no app que o F8 funciona com o foco dentro do jogo; se não funcionar, tratar a tecla no `KeyDown` do WebView2 do `AccountPane` e repassar ao form.
    - **Pausar ou repausar:** `ate = agora + 30 min` e `PausarAutomacao(ate)` em todos os `_servicos`.
    - **Retomar:** `RetomarAutomacao()` em todos.
    - A pausa vale só na memória.
  - `PainelLateral` (para o `DeckForm`): eventos `ReconectarAlterado(bool)` e `RetomarPausaPedido()`, e o método `DefinirReconectar(bool)`. O "Retomar" da aba Automação chama `RetomarPausaPedido`.

- [ ] **Step 1: Escrever os testes das vistas**
  - `TextoModo_para_cada_modo`
  - `Segurado_aparece_com_o_motivo_e_como_recusado`
  - `TextoPausa_arredonda_para_cima_e_some_quando_vence`
  - `Faixa_mostra_o_modo_e_Pausado_ganha`
  - `Faixa_nao_mostra_automacao_em_manual`
  - Remover ou ajustar os testes de `TextoSimulacao`.
- [ ] **Step 2: Rodar e ver falhar**. Run: `dotnet test … --filter "VistaAutomacao|VistaSessao|VistaOpcoes"`.
- [ ] **Step 3: Implementar as vistas e a UI**
  - **Seletor de modo:** `UiSegment` no lugar de `Chave("ligada", …)`.
    - Escolher Automático sem `AutomaticoConfirmado` abre `DeckBox.Confirm(FindForm(), TextoConfirmarAutomatico, "Modo Automático", "Ligar o Automático")`.
    - Sem confirmação, o seletor volta ao modo anterior.
    - Com confirmação, grava `Modo = Automatico` e `AutomaticoConfirmado = true`.
  - **Linha de estado** abaixo do seletor: o texto do modo, a pausa com o botão "Retomar" e o aviso de recuo em `Theme.Warn`.
  - **Os demais controles** seguem habilitados com `p.Ligada`, como hoje.
- [ ] **Step 4: Rodar a suíte inteira, o format e o self-test e olhar os PNGs**.
  - Run:
    - `dotnet test …`
    - `dotnet format --verify-no-changes`
    - `dotnet build PokeIdleMulti/PokeIdleMulti.csproj`
    - `PokeIdleMulti/bin/Debug/net8.0-windows/PokeIdleMulti.exe --self-test`
  - Expected: testes verdes, format limpo e o self-test sem falhas novas (baseline: 132 OK e as 2 falhas antigas do cabeçalho).
  - Abrir os `%TEMP%\PokeIdleDeck-*.png` da aba Automação e conferir que nada sai cortado nem desalinhado.
- [ ] **Step 5: Commit** (só com o pedido do usuário) `feat: seletor de modo, pausa geral e opção de reconexão`

---

### Task 8: Self-test, documentação e entrega

**Files:**
- Modify: `PokeIdleMulti/DeckForm.Painel.cs` (self-test da automação, em torno da linha 510)
- Modify: `CHANGELOG.md` e `README.md` do repositório do Deck

**Interfaces:**
- Consumes: tudo acima.

- [ ] **Step 1: Estender o self-test da automação**
  - **Recomendar:** a aba mostra `TextoModo(Recomendar)`. Um clique de Viajar é do usuário e sai de verdade em qualquer modo, então não serve para provar a simulação; ela fica coberta pelos testes do guardião.
  - **Automático confirmado** por preferência, sem diálogo: `servico.Viajar("oddish")` produz uma linha `hunt.select` "enviado" ou "confirmado" na página de teste.
  - **Pausa:** `PausarAutomacao(agora + 30 min)` faz a faixa mostrar "Pausado"; `RetomarAutomacao` tira.
  - A reconexão fica coberta pelos testes do `VigiaReconexao` (Task 6). Registrar isso no ledger como `Ruling`: forçar a queda do socket do jogo no self-test exigiria derrubar a conexão real.
- [ ] **Step 2: Rodar o self-test**. Expected: os itens novos "OK", sem falhas novas além das 2 antigas.
- [ ] **Step 3: Atualizar a documentação**
  - **CHANGELOG:** entrada "Adicionado" com os modos, o envio real, a pausa (botão e F8), a cura, o recuo e a reconexão.
  - **README:** o uso dos modos e da pausa.
- [ ] **Step 4: Publicar e abrir para o usuário conferir**
  - Fechar o Deck aberto só com o OK do usuário.
  - Rodar `dotnet publish …` (comando nas notas do projeto).
  - Copiar `PokeIdleMulti.exe` para `PokeIdleDeck.exe`.
- [ ] **Step 5: Commit** (só com o pedido do usuário) `docs: modos da automação e reconexão`
