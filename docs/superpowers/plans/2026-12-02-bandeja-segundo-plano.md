# Bandeja, segundo plano e correções — Plano

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development.

**Goal:** sincronização acontece sem a pessoa abrir nada: Windows na bandeja com início automático e Android em segundo plano. Mais a correção do aviso falso do firewall e da rolagem do Início.

**Spec:** docs/superpowers/specs/2026-12-01-sincronizacao-android-design.md §14 (adendo).

## Global Constraints
- .NET 10. WPF + WPF-UI 4.3.0. MAUI net10.0-android. Textos em português exatamente como no §14.
- Commits só com o nome do usuário, sem Co-Authored-By nem menção a IA.
- Nada fora do repositório, exceto pastas temporárias novas. Nada de screenshots. Não instalar ferramentas novas (pacotes NuGet são permitidos).

### Task 1: Windows — bandeja, início automático, instância única, aviso do firewall
**Files:** src/Financas.App (App.xaml.cs, MainWindow, Configurações → nova opção, Infra/Bandeja*.cs, Infra/InicioAutomatico*.cs), installer/Financas.iss, tests onde houver lógica pura.
- Opção "Iniciar com o Windows (na bandeja)" em Configurações, marcada por padrão. Quando desmarcada, mostra a frase do §14. Liga e desliga o valor `Run` (HKCU) com `"<exe>" --bandeja`.
- `--bandeja`: inicia sem mostrar a janela. Fechar (X) esconde na bandeja, com o aviso só na primeira vez. Menu Abrir/Sair. Duplo clique no ícone abre. Sair encerra tudo e para o servidor, como no OnExit atual.
- Instância única: um Mutex nomeado por usuário. Uma segunda execução sinaliza a primeira (EventWaitHandle ou pipe nomeado) para mostrar a janela e depois encerra.
- Instalador: `[Registry]` HKCU Run "Sistema Casa & Metas" = `"{app}\Financas.App.exe" --bandeja`, com `uninsdeletevalue`. Firewall: depois de `ExecutarElevado`, verificar com `Exec` (sem elevar) `netsh advfirewall firewall show rule name="..."`. O aviso só aparece se o código de saída for diferente de 0.
- Verificar: dotnet build/test. Compilar o .iss com o ISCC do `CASAMETAS_ISCC` (variável de usuário) sem executar o instalador. Rodar o app com `FINANCAS_DB` temporário e `--bandeja` para confirmar que a porta 47800 escuta e que não aparece janela. Encerrar o processo depois. Remover qualquer valor `Run` criado durante o teste.

### Task 2: Windows — rolagem do Início com a roda do mouse
**Files:** src/Financas.App/Views/InicioPage.xaml(.cs).
- Os gráficos do LiveCharts capturam a roda do mouse. Repassar o PreviewMouseWheel dos gráficos para o ScrollViewer do Início (sem zoom nos gráficos), de forma que a roda role o painel em qualquer ponto. Usar um attached behavior pequeno ou um tratamento na página.
- Verificar: build. Descrever a checagem visual para o usuário.

### Task 3: Android — sincronização em segundo plano
**Files:** src/Financas.Mobile (Platforms/Android worker, MauiProgram, App.xaml.cs, Navegacao/overlay), src/Financas.Application/Sincronizacao/Celular (lógica testável).
- WorkManager periódico de 15 min, com restrição NetworkType UNMETERED e trabalho único (`ExistingPeriodicWorkPolicy.Keep`), agendado ao iniciar o app quando vinculado. O worker resolve os serviços do MAUI, garante o banco inicializado e chama o mesmo sincronizador. Nunca lança exceção (falha vira Retry ou Success com log). Pacote Xamarin.AndroidX.Work.Runtime compatível com net10.
- Revogado ou sem vínculo: o worker não faz nada.
- Bloqueio "Sincronizando…" só no ⟳ manual. Ao abrir ou voltar ao app, sincroniza sem bloquear, com "Sincronizando…" na barra de status.
- Testes da lógica pura (quando bloquear, quando o worker deve rodar). Build Android 0 erros. dotnet test PASS.
