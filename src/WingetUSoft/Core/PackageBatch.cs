namespace WingetUSoft;

/// <summary>Un elemento del lote que falló y el motivo, ya en el idioma de la interfaz.</summary>
public sealed record PackageBatchFailure<T>(T Item, string Reason);

/// <summary>Resultado de un lote de instalaciones o desinstalaciones.</summary>
/// <param name="Succeeded">Elementos terminados con éxito.</param>
/// <param name="Failed">Elementos en los que winget falló.</param>
/// <param name="NotCompleted">
/// Elementos sin terminar al cancelar, incluido el que estaba en curso: de ese no se sabe en qué estado quedó.
/// </param>
/// <param name="Cancelled">True si el usuario canceló el lote.</param>
public sealed record PackageBatchResult<T>(
    IReadOnlyList<T> Succeeded,
    IReadOnlyList<PackageBatchFailure<T>> Failed,
    int NotCompleted,
    bool Cancelled);

/// <summary>
/// Recorre un lote de operaciones de winget, de una en una. Lógica sin UI ni procesos: la operación llega como
/// delegado, así que se prueba con un doble.
/// </summary>
/// <remarks>
/// Nació para la desinstalación en lote (v1.15.0) y se sacó aquí al llegar la instalación en lote de Buscar: las dos
/// necesitan exactamente lo mismo (un fallo no corta el lote, cancelar sí) y dos copias del bucle acabarían
/// divergiendo.
/// </remarks>
public static class PackageBatch
{
    /// <summary>
    /// Ejecuta la operación sobre cada elemento en orden. Un fallo no corta el lote; cancelar sí, y lo pendiente no se
    /// intenta.
    /// </summary>
    /// <param name="items">Elementos del lote.</param>
    /// <param name="operation">Instala o desinstala un elemento.</param>
    /// <param name="onStarting">Se llama antes de cada elemento, con su posición (desde 1).</param>
    /// <param name="onSucceeded">Se llama al terminar bien un elemento.</param>
    /// <param name="onFailed">Se llama cuando un elemento falla.</param>
    /// <param name="cancellationToken">Cancela el lote.</param>
    public static async Task<PackageBatchResult<T>> RunAsync<T>(
        IReadOnlyList<T> items,
        Func<T, CancellationToken, Task<UpgradeResult>> operation,
        Action<T, int>? onStarting = null,
        Action<T>? onSucceeded = null,
        Action<PackageBatchFailure<T>>? onFailed = null,
        CancellationToken cancellationToken = default)
    {
        var succeeded = new List<T>();
        var failed = new List<PackageBatchFailure<T>>();

        for (int i = 0; i < items.Count; i++)
        {
            if (cancellationToken.IsCancellationRequested)
                return new PackageBatchResult<T>(succeeded, failed, items.Count - i, Cancelled: true);

            var item = items[i];
            onStarting?.Invoke(item, i + 1);

            PackageBatchFailure<T>? failure = null;
            try
            {
                // SIN ConfigureAwait(false), a propósito: los avisos tocan controles y tienen que volver al hilo de
                // la interfaz. Es el mismo error que rompió los lotes de actualización de la 1.8.8 a la 1.10.0 (F-19).
                var result = await operation(item, cancellationToken);
                if (result.Success)
                {
                    succeeded.Add(item);
                    onSucceeded?.Invoke(item);
                }
                else
                {
                    failure = new PackageBatchFailure<T>(item, result.GetFailureReason());
                }
            }
            catch (OperationCanceledException)
            {
                return new PackageBatchResult<T>(succeeded, failed, items.Count - i, Cancelled: true);
            }
            catch (Exception ex)
            {
                failure = new PackageBatchFailure<T>(item, ex.Message);
            }

            if (failure is not null)
            {
                failed.Add(failure);
                onFailed?.Invoke(failure);
            }
        }

        return new PackageBatchResult<T>(succeeded, failed, 0, Cancelled: false);
    }
}
