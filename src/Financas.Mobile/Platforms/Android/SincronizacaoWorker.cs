using Android.Content;
using Android.Runtime;
using AndroidX.Work;
using Financas.Application.Sincronizacao.Celular;
using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;
using Java.Util.Concurrent;

namespace Financas.Mobile;

/// <summary>
/// Sincronização em segundo plano (spec §14): WorkManager a cada ~15 min (o mínimo do Android), só em rede sem
/// cobrança (Wi-Fi), sem notificação; o Android escolhe o momento (Doze, economia de bateria). Trabalho único com a
/// política Update (WorkManager 2.8+): agendar de novo aplica restrições e intervalo desta versão do app sem
/// reiniciar a contagem do período (Keep ignoraria mudanças; Replace reiniciaria a cada abertura do app).
/// </summary>
public static class SegundoPlano
{
    public const string NomeTrabalho = "casametas-sync";
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(15);

    /// <summary>Agenda se ainda não estiver agendado. Nunca lança (o app funciona sem o segundo plano).</summary>
    public static void Agendar()
    {
        try
        {
            var restricoes = new Constraints.Builder()
                .SetRequiredNetworkType(NetworkType.Unmetered!)
                .Build();
            var pedido = (PeriodicWorkRequest)new PeriodicWorkRequest.Builder(
                    Java.Lang.Class.FromType(typeof(SincronizacaoWorker)), (long)Intervalo.TotalMinutes, TimeUnit.Minutes!)
                .SetConstraints(restricoes)
                .Build();
            WorkManager.GetInstance(Android.App.Application.Context)
                .EnqueueUniquePeriodicWork(NomeTrabalho, ExistingPeriodicWorkPolicy.Update!, pedido);
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "SegundoPlano.Agendar");
        }
    }
}

/// <summary>
/// Roda na thread do WorkManager (pode bloquear) e espera a sincronização por até <see cref="Limite"/>. O processo pode
/// ter sido iniciado só para isto, sem tela: os serviços vêm do MAUI (o MauiApplication monta o app e a injeção de
/// dependências no OnCreate, com ou sem Activity). Nunca lança e sempre devolve Success: sem vínculo, desvinculado ou
/// sem Wi-Fi não há o que repetir, e falha de rede (PC desligado) se resolve na próxima rodada periódica; Retry só
/// adiantaria tentativas com o PC provavelmente ainda desligado.
/// O nome Java é fixo: o WorkManager guarda o nome da classe do trabalho agendado entre versões do app.
/// </summary>
[Register("br.casametas.app.SincronizacaoWorker")]
public sealed class SincronizacaoWorker(Context contexto, WorkerParameters parametros) : Worker(contexto, parametros)
{
    public static readonly TimeSpan Limite = TimeSpan.FromMinutes(2);

    public override Result DoWork()
    {
        try
        {
            if (IPlatformApplication.Current?.Services is not { } servicos) return Result.InvokeSuccess();
            if (!Task.Run(() => ExecutarAsync(servicos)).Wait(Limite))
                Registro.Info("Sincronização em segundo plano passou de 2 min; continua sem o WorkManager esperar.");
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "SincronizacaoWorker");
        }
        return Result.InvokeSuccess();
    }

    private static async Task ExecutarAsync(IServiceProvider servicos)
    {
        await servicos.GetRequiredService<InicializacaoCelular>().GarantirAsync();
        var resultado = await servicos.GetRequiredService<SincronizadorCelular>().SincronizarEmSegundoPlanoAsync();
        // Com o app aberto, a barra e as listas (Início, Lançamentos) recarregam; RegistrarAsync não lança.
        if (PoliticaSincronizacao.AtualizaTelas(resultado))
            await servicos.GetRequiredService<SincronizacaoViewModel>().RegistrarAsync(resultado!);
    }
}
