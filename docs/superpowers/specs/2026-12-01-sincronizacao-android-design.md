# Sistema Casa & Metas — App Android e Sincronização — Documento de Design

Data: 2026-12-01 · Status: rascunho para aprovação
Base: v1.0.0 Windows (`docs/superpowers/specs/2026-12-01-financas-design.md`), branch `feature/sistema-financas`.

## 1. Intenção

Hoje o Sistema Casa & Metas é um app Windows usado por uma pessoa. A família quer **lançar despesas e recebimentos pelo celular, na hora em que acontecem** ("sorvete R$ 10" na rua), e ver os gráficos no celular. O Windows continua sendo o **centro da família**: é onde ficam a família, os usuários e as categorias, e é com ele que os celulares trocam dados.

Tudo acontece **dentro de casa, na rede Wi-Fi**: não existe servidor, nuvem, conta online nem custo mensal. Quem instala o sistema em qualquer Windows tem a família pronta para vincular celulares.

Exemplo-guia: Clayton lança "Sorvete R$ 10, pago" no celular, na rua, sem internet. Em casa, abre o app com o PC ligado; o app acha o PC, envia o sorvete e recebe o que a esposa lançou no PC e no celular dela. O Windows e os dois celulares mostram "Última sincronização: hoje 19:42".

## 2. Objetivos

- **Família e usuários no Windows**: uma família por instalação (nome + chave secreta), com usuários (ex.: Clayton, Esposa). Cada lançamento registra **quem lançou**.
- **App Android** com:
  - lançamentos completos, iguais ao Windows: único, fixo mensal e parcelado; despesa e recebimento; baixa, estorno; editar/excluir com escopo "só este / este e próximos / todos";
  - Início com resumo do mês e gráficos;
  - funcionamento **sem o PC** (cópia local completa dos dados da família).
- **Sincronização nos dois sentidos** quando o app é aberto (ou o usuário toca em "Sincronizar") no mesmo Wi-Fi que o PC ligado com o sistema aberto.
- **Vínculo por QR code**: o Windows mostra um QR; lido pela câmera do celular, **baixa o APK direto do PC pela rede**; lido de novo pelo app, **vincula** o celular à família e ao usuário.
- **Descoberta automática do PC na rede** (sem digitar ou fixar IP).
- **"Última sincronização"** visível no celular e, por celular, no Windows.
- **Desvincular** um celular pelo Windows (celular perdido).
- **Migração** do banco atual sem perder nada: os dados existentes passam a pertencer à família e ao primeiro usuário.

## 3. Não-objetivos

- Sincronizar pela internet / fora de casa; servidor ou nuvem.
- Sincronização em segundo plano ou automática com o app fechado (decidido: só ao abrir o app ou tocar em Sincronizar).
- iPhone; publicação na Play Store (pode vir depois sem refazer o app).
- Gerenciar categorias, usuários, família ou celulares pelo celular.
- Várias famílias no mesmo Windows; vários PCs Windows na mesma família.
- Login com senha por usuário; e-mail.
- Tempo real / ver o lançamento do outro aparecer na hora.

## 4. Anti-objetivos (falha mesmo funcionando)

- **Perder lançamentos** ou baixas na sincronização.
- **Duplicar lançamentos** (principalmente ocorrências de contas fixas e parcelas geradas nos dois lados).
- Um celular **vincular-se ou enviar dados ao PC de outra família** (ex.: o mesmo sistema instalado na casa de um parente, na mesma rede).
- **Alguém na mesma rede** (visitante no Wi-Fi) conseguir ler ou gravar dados da família.
- Celular e PC chegarem a **resultados diferentes** para a mesma regra (parcelas, datas, totais).

## 5. Restrições

- Windows: o app WPF atual (.NET 10, WPF-UI, EF Core 10 + SQLite).
- Android: .NET MAUI (.NET 10), Android 8.0+ (API 26) — **decisão do assistente**, revisável.
- Distribuição do APK **fora da Play Store**: o Android pede uma vez para permitir "instalar de fonte desconhecida" (aceito pelo usuário).
- Português do Brasil, R$, dd/MM/yyyy nos dois apps.
- Sem dependência de serviço externo em tempo de execução.
- Commits e PRs só com o nome do usuário (sem atribuição a ferramentas de IA).

## 6. Abordagens consideradas

| Abordagem | Prós | Contras |
|---|---|---|
| **App em .NET MAUI (escolhida)** | Reaproveita Domain e Application (e seus testes) — regras idênticas nos dois lados, essencial para não duplicar nem divergir; mesmo EF Core/SQLite; gráficos da mesma família (LiveCharts2) | Visual um pouco menos "nativo"; APK ~30–40 MB |
| App nativo Kotlin | Visual mais polido, APK menor | Todas as regras reescritas e mantidas em duplicata; risco direto de divergência |
| Flutter | Visual bonito, abre caminho para iPhone | Mesmo problema de regras duplicadas (Dart) |

Para a topologia, considerou-se servidor na nuvem (descartado: custo, manutenção, dados fora de casa) e o PC buscar dados no celular (descartado: o Android congela apps fechados; o celular é quem inicia).

## 7. Decisões tomadas com o usuário

- O **Windows é o centro**; celulares sincronizam com ele; sem servidor.
- **Família** é a fronteira de isolamento; dentro dela há **usuários**; cada celular é de um usuário.
- **Só na rede local**; o app encontra o PC sozinho.
- Sincroniza **quando o app é aberto em casa** (opção A); nada em segundo plano.
- **Vínculo por QR code**, e o mesmo QR baixa o APK do PC pelo Wi-Fi; botão alternativo para salvar o APK e mandar por WhatsApp.
- **Dentro da família todos veem tudo**; qualquer membro pode dar baixa/editar; o lançamento mostra quem lançou.
- No celular: **lançamentos completos e gráficos**; categorias, usuários e família só no Windows.
- Conflito: **vale a última alteração**; pagos continuam protegidos contra edição em lote.
- No Windows, **seletor de usuário sem senha**.
- Dados atuais migram para a família e o primeiro usuário.
- Tecnologia do app: **.NET MAUI**.
- Instalador **pede administrador uma vez** para liberar o firewall na rede privada.

## 8. Arquitetura

### 8.1 Projetos

```
src/
├─ Financas.Domain            (existente) + Usuario, Familia, Dispositivo, campos de sincronização
├─ Financas.Application       (existente) + serviços de sync (lado PC e lado celular), usuário atual
├─ Financas.Infrastructure    (existente) + migração; usado também no Android
├─ Financas.Sync.Contratos    (novo) DTOs do protocolo, versão do protocolo, criptografia/assinatura
├─ Financas.App               (existente, WPF) + servidor local, descoberta, telas de família/celulares
└─ Financas.Mobile            (novo, MAUI Android)
tests/
├─ Financas.Domain.Tests, Financas.Application.Tests (existentes, ampliados)
└─ Financas.Sync.Tests        (novo) PC e celular simulados em memória, sincronização ponta a ponta
```

Domain, Application, Infrastructure e Sync.Contratos são `net10.0` puros e rodam nos dois apps. O que é específico de plataforma (caminho do banco, câmera, rede, UI) fica em App e Mobile.

### 8.2 Identificadores e campos de sincronização

- Todas as entidades sincronizadas (Lancamento, Recorrencia, Categoria, Usuario) passam a ter **Id `Guid`** (hoje `int`).
- Campos novos em cada uma: `AlteradoEm` (UTC), `AlteradoPorDispositivo`, `Excluido` (exclusão marcada; o registro não é apagado), e no PC um contador `Versao` (sequência global crescente, atribuída pelo PC a cada gravação).
- `Lancamento` e `Recorrencia` ganham `UsuarioId` (quem lançou).
- **Ocorrências geradas têm Id determinístico**: derivado de `(RecorrenciaId, chave da ocorrência)`, onde a chave é o **mês de competência** para fixo mensal e o **número da parcela** para parcelado (UUID v5 ou equivalente). Assim, PC e celular que gerarem "luz de março" produzem **o mesmo registro**.
- Regras que garantem que a geração nos dois lados não estrague nada:
  - O gerador **nunca sobrescreve** uma ocorrência que já existe localmente (editada ou não) e **nunca recria** uma ocorrência marcada como excluída.
  - Uma ocorrência recém-gerada e nunca editada é enviada marcada como "gerada"; ao chegar, **não vence** um registro já existente com o mesmo Id.
- Edição em lote continua mudando só o dia, nunca o mês — o que mantém a chave de competência estável.
- **Divisão de regra ("este e próximos")**: a nova Recorrencia recebe Id **determinístico** derivado de `(Id da regra antiga, mês do corte)`, para que dois aparelhos que dividam a mesma regra no mesmo ponto convirjam. As ocorrências pendentes movidas para a nova regra recebem o Id determinístico da nova regra (as antigas ficam marcadas como excluídas) — **decisão do assistente**.
- **`GeradoAte` é local de cada aparelho** e não sincroniza: completar a janela não conta como alteração da regra e não mexe em `AlteradoEm` — **decisão do assistente**.
- **Limpeza após mesclar (PC é a autoridade)**: depois de aplicar uma rodada, o PC marca como excluída toda ocorrência **gerada, pendente e nunca editada** que caia fora do intervalo atual da sua regra (regra encerrada, dividida ou excluída). Essas exclusões voltam aos celulares na mesma resposta — **decisão do assistente**.
- **Migração v1**: a chave de competência das ocorrências existentes vem do mês do vencimento; se houver colisão (ocorrência movida de mês com "só este" na v1), a ocorrência mantém um Id aleatório — **decisão do assistente**.

### 8.3 Protocolo de sincronização

- **Quem inicia**: sempre o celular. O PC só responde.
- **Transporte**: HTTP na rede local, servido por um servidor leve embutido no processo WPF (ASP.NET Core/Kestrel), ativo **enquanto o sistema Windows estiver aberto**. Porta fixa padrão (ex.: 47800) — **decisão do assistente**.
- **Descoberta**: o celular envia um broadcast UDP na rede; o PC responde com um identificador público da família e a porta. O celular **ignora** respostas cuja família não seja a sua. Se a descoberta falhar, tenta o último endereço conhecido.
- **Rodada de sincronização** (uma requisição de ida e volta, ou poucas):
  1. Celular envia: Id do dispositivo, versão do protocolo, seu **cursor** (a maior `Versao` do PC que já recebeu) e todas as alterações locais ainda não enviadas.
  2. PC aplica cada alteração: se o registro não existe, cria; se existe, **vence o `AlteradoEm` mais recente** (empate: Id do dispositivo, para ser determinístico); regra de "gerada não vence existente" (8.2). Toda gravação no PC recebe nova `Versao`.
     - **Pagamento nunca se perde**: cada alteração enviada carrega a `Versao` do PC em que se baseou e a **intenção** (`Normal`, `EdicaoEmLote`, `ExclusaoEmLote`, `Estorno`, `Exclusao`). Se o registro no PC está **Pago** e a alteração recebida o deixaria pendente ou excluído, ela só é aplicada quando a intenção é `Estorno` ou `Exclusao` (ação explícita sobre aquele item) **e** se baseou numa versão em que ele já estava pago. Edições/exclusões em lote nunca mudam um item pago, venha de onde vier. O mesmo vale no celular ao aplicar a resposta do PC — **decisão do assistente**, para cumprir "pagos protegidos" e "não perder baixas".
  3. PC responde com todos os registros com `Versao` > cursor (inclusive os que acabou de aplicar e exclusões marcadas) e o novo cursor.
  4. Celular aplica a resposta, marca suas alterações como enviadas, grava o cursor e a hora da **última sincronização**. PC grava a última sincronização daquele dispositivo.
- **Categorias** são só do PC para o celular (o celular não as altera).
- **Configuração do painel** (quais gráficos) é **local** de cada aparelho e não sincroniza.
- Depois de sincronizar, o celular roda o "completar janela de 12 meses" das recorrências, como o Windows já faz ao abrir; os Ids determinísticos evitam duplicar.
- **Época do banco**: o PC tem um `IdBanco` + `Epoca`. Se o banco for restaurado de um backup ou trocado, a época muda; o celular, ao ver época diferente da sua, **reenvia tudo o que tem** (o PC mescla pelas regras normais) e recomeça o cursor do zero. Assim um backup antigo não faz ninguém perder lançamentos — **decisão do assistente**.
- **Versão do protocolo** incompatível: a sincronização é recusada com mensagem clara ("Atualize o app no celular" / "Atualize o sistema no Windows").
- **Relógio**: a regra "última alteração vence" usa o relógio de cada aparelho; diferenças de alguns minutos são aceitas. Se o relógio do celular estiver muito diferente do PC (ex.: > 5 min), o app avisa — **decisão do assistente**.

### 8.4 Segurança e isolamento

- Ao criar a família, o Windows gera uma **chave da família** (aleatória, 256 bits) guardada **no próprio banco** (sem DPAPI): assim backup e troca de PC levam a família junto e os celulares continuam funcionando. O banco já contém todos os dados em claro, então protegê-lo à parte não acrescentaria segurança real — **decisão do assistente**.
- **Vínculo**: na tela "Adicionar celular" o Windows gera um **código de vínculo de uso único** que vale só enquanto a tela estiver aberta. O QR contém o endereço do PC e, no fragmento da URL (parte que o navegador **não** envia ao servidor), o código, a família e o usuário. O app troca esse código pela **chave do dispositivo** (única por celular, guardada no armazenamento seguro do Android). A chave do dispositivo é **derivada** da chave da família + Id do dispositivo (HKDF), de modo que o PC a recalcula sem guardá-la — **decisão do assistente**.
- **Toda requisição** de sincronização é autenticada com a chave do dispositivo, e o conteúdo vai **cifrado** (ex.: AES-GCM com chave derivada). Quem está no Wi-Fi sem a chave não lê nem grava nada. Um PC de outra família não tem a chave e é ignorado.
- **Desvincular** um celular invalida a chave dele (o Id entra na lista de revogados); as próximas tentativas são recusadas. No celular desvinculado os dados locais **não são apagados**: o app passa a "somente leitura", mostra quantas alterações ficaram sem enviar e oferece "Vincular de novo". Se for vinculado de novo **à mesma família**, as alterações pendentes são enviadas na primeira sincronização; se for vinculado a outra família, os dados locais são descartados (com aviso e confirmação) — **decisão do assistente**.
- O servidor do PC **só entrega o APK** e só aceita vínculos **enquanto a tela "Adicionar celular" estiver aberta**. Fora disso só responde a sincronizações autenticadas.
- O instalador do Windows cria a regra de firewall **apenas para rede privada** (entrada TCP da porta de sincronização e UDP da descoberta, só para o executável do sistema). Para isso **pede administrador uma vez** (aviso do UAC) — decidido pelo usuário. A instalação continua **por usuário** (mesma pasta e mesmo `AppId` da v1, para que a atualização substitua a v1 sem desinstalar); só a criação da regra roda elevada. A desinstalação remove a regra.

### 8.5 Distribuição do app

- O APK é gerado e **assinado** no build do Windows (`publish.ps1`) e incluído no instalador.
- A **chave de assinatura do APK** fica fora do repositório (perdê-la impede atualizar o app sem desinstalar) — o usuário guarda uma cópia.
- Caminhos para instalar: (a) QR lido pela câmera → download do APK pelo PC; (b) botão "Salvar APK" no Windows para mandar por WhatsApp.
- Quando o Windows é atualizado com um APK mais novo, o app avisa na sincronização "Nova versão disponível" e oferece baixar do PC — **decisão do assistente**.

## 9. Modelo de dados — mudanças

- **Familia** (uma linha): Id, Nome, ChaveFamilia (protegida), IdPublico (usado na descoberta).
- **Usuario**: Id, Nome, Ativo, campos de sync. Usuário com lançamentos não é excluído, só desativado.
- **Dispositivo** (só no PC): Id, UsuarioId, Nome do aparelho, hash da chave, VinculadoEm, UltimaSincronizacao, Revogado.
- **Lancamento / Recorrencia / Categoria**: Id `Guid`, UsuarioId (exceto Categoria), AlteradoEm, AlteradoPorDispositivo, Excluido, Versao (PC).
- **No celular**: estado de sincronização (cursor, última sincronização, endereço do PC, Id do dispositivo, flag "pendente de envio" por registro). A chave fica no armazenamento seguro, não no banco.
- **Migração do banco v1** (no Windows, com o backup automático que já existe):
  - converte Ids `int` → `Guid` mantendo todas as relações;
  - ocorrências já geradas de recorrências recebem o **Id determinístico** (8.2), para o celular não as duplicar;
  - na primeira abertura após atualizar, o Windows pede **nome da família** e **nome do primeiro usuário**; todos os lançamentos e recorrências existentes passam a ser desse usuário.

## 10. Regras de negócio

- Todas as regras da v1 (§10 do design original) valem **igualmente no celular**, por ser o mesmo código.
- Exclusões de lançamentos e recorrências viram **exclusão marcada** nos dois lados (a tela não mostra; a sincronização propaga).
- Lançamento feito no Windows fica no nome do **usuário selecionado** no seletor.
- Proteção dos pagos continua: edição/exclusão em lote não altera itens pagos, mesmo vindo de outro aparelho.
- "Última alteração vence" é por registro inteiro (não campo a campo) — **decisão do assistente**, mais simples e previsível.

## 11. Telas

### 11.1 Windows (novidades)

- **Seletor de usuário** no topo (ex.: "Lançando como: Clayton ▾").
- **Lançamentos**: coluna/indicador "Por" (quem lançou).
- **Configurações → Família**: nome da família; usuários (adicionar, renomear, desativar); **celulares vinculados** (usuário, aparelho, última sincronização, botão Desvincular); botão **Adicionar celular**; botão **Salvar APK**.
- **Adicionar celular** (diálogo): escolher usuário → QR grande + instruções em 3 passos ("1. Aponte a câmera… 2. Instale… 3. No app, toque em Vincular e leia este QR de novo"). Fecha sozinho quando o celular vincula.
- **Primeira abertura após atualizar**: diálogo pedindo nome da família e do primeiro usuário.
- Indicação discreta de "Última sincronização" (por celular) na tela Início ou na barra lateral — **local exato fica ao construtor**.

### 11.2 Android

```
┌──────────────────────────┐
│ Casa & Metas    Dez/2026 │
│ ⟳ Última sinc.: hoje 19:42│
├──────────────────────────┤
│ Recebido   R$ 5.200,00   │
│ Gasto      R$ 3.110,00   │
│ Saldo      R$ 2.090,00   │
│ ⚠ 2 vencidas · 3 a vencer│
│ [gráfico] [gráfico]      │
├──────────────────────────┤
│ Início  Lançamentos  ⟳   │
└──────────────────────────┘        (+) lançar
```

- **Vincular** (primeira abertura): botão "Ler QR do computador" (câmera).
- **Início**: resumo do mês, alertas, gráficos (escolha dos gráficos local).
- **Lançamentos**: lista do mês com navegação de mês, filtros (Vencidos, A vencer, tipo), quem lançou; botão (+) com formulário completo (único/fixo/parcelado, "já pago"); tocar no item: baixa, estorno, editar, excluir (com escopo quando se repete).
- **Sincronizar**: ao abrir o app tenta automaticamente; botão manual; estados: "Sincronizado", "Computador não encontrado — confira se está no Wi-Fi de casa e o sistema aberto", "Celular desvinculado".
- Sem telas de categorias, usuários ou família.

## 12. Testes

- **Domain/Application**: Id determinístico (mesma recorrência/mês → mesmo Id); gerador não sobrescreve nem recria excluídos.
- **Sync.Tests** (PC e dois celulares em memória, relógio falso):
  - lançamento no celular chega ao PC e ao outro celular;
  - recorrência criada no celular, janela completada nos dois lados, **zero duplicatas**;
  - edição concorrente: última alteração vence; gerada não vence editada;
  - exclusão propaga e não "ressuscita" pela geração;
  - item pago protegido em edição em lote vinda do celular;
  - dispositivo desvinculado é recusado; requisição sem chave/assinatura inválida é recusada; família diferente é ignorada;
  - versão de protocolo incompatível é recusada com mensagem;
  - baixa no celular + edição/exclusão em lote no PC antes de sincronizar: **a baixa sobrevive**;
  - regra dividida ("este e próximos") nos dois aparelhos no mesmo mês: convergem, sem duplicatas; regra encerrada num lado e janela completada no outro: ocorrências excedentes somem;
  - banco do PC restaurado de backup (época nova): celular reenvia tudo e nada se perde;
  - celular desvinculado e vinculado de novo à mesma família: pendências enviadas.
- **Migração**: banco v1 real de teste → v2 sem perda, relações preservadas, Ids determinísticos nas ocorrências.
- **Manual**: instalar APK pelo QR, vincular, sincronizar com Wi-Fi real, firewall, desvincular.

## 13. Deixado ao construtor

- Biblioteca de leitura de QR no MAUI e de geração de QR no WPF.
- Formato exato das mensagens do protocolo e da cifragem, desde que cumpram 8.4.
- Detalhes visuais do app Android (seguindo o tema do Windows: cores das categorias, claro/escuro do sistema).
- Organização interna dos novos serviços e ViewModels.
- Instalação do ambiente de build Android (workload MAUI, Android SDK, JDK) — o construtor lista o que precisa ser instalado e pede confirmação antes.

## 14. Adendo (2026-12-02): sincronização sem ninguém precisar abrir nada

**Por quê.** O usuário vai compartilhar o sistema com pessoas que não são técnicas. Exigir o app aberto no celular e o sistema aberto no Windows ao mesmo tempo faria parecer que "não funciona". Isto substitui a decisão "sincroniza só ao abrir / sem segundo plano" (§7).

**Windows: bandeja e início automático**
- Nova opção em Configurações: **"Iniciar com o Windows (na bandeja)"**. Vem **marcada** após a instalação. Desmarcada, mostra: "Com esta opção desligada, os celulares só sincronizam enquanto o sistema estiver aberto ou na bandeja."
- Início automático: valor em `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` com o argumento `--bandeja`. Abre escondido, só o ícone perto do relógio. O instalador cria o valor e a desinstalação o remove.
- Fechar a janela (X) esconde o sistema na bandeja, com o servidor de sincronização ativo. Na primeira vez aparece o aviso "O Sistema Casa & Metas continua na bandeja para sincronizar com os celulares." O menu da bandeja tem **Abrir** e **Sair**; só Sair encerra de vez.
- Instância única: abrir o sistema de novo com ele já na bandeja mostra a janela existente, sem abrir uma segunda cópia.

**Android: segundo plano**
- Sincronização periódica pelo WorkManager, a cada ~15 min (o mínimo do Android), só com rede Wi-Fi/sem cobrança. Usa o mesmo sincronizador, que não roda duas vezes ao mesmo tempo. Sem notificação.
- Abrir o app e o botão ⟳ continuam sincronizando na hora.
- O bloqueio "Sincronizando…" aparece só quando a pessoa toca em ⟳. Ao abrir o app, a sincronização roda sem bloquear, e a barra de status mostra "Sincronizando…".

**Correções junto**
- Instalador: o aviso do firewall só aparece se, depois da tentativa, as regras realmente não existirem. A verificação é feita com `netsh ... show rule`, sem precisar de administrador.
- Início no Windows: a roda do mouse precisa rolar o painel também com o ponteiro em cima dos gráficos.

**Depois (fora deste adendo):** app para iPhone (Mac ou GitHub Actions macOS, conta Apple Developer, TestFlight) e atualização automática pelo GitHub.
