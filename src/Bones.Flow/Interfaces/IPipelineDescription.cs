using System;
using System.Collections.Generic;

namespace Bones.Flow
{
    /// <summary>
    /// Composition d'une pipeline construite, en lecture seule. Sert aux tests de conformité
    /// (vérifier qu'une pipeline contient bien une garde donnée) sans rien insérer à l'exécution.
    /// Les pipelines résolues comme ICommandHandler / IQueryHandler l'implémentent : caster vers cette interface.
    /// </summary>
    public interface IPipelineDescription
    {
        /// <summary>
        /// Types concrets des middlewares (gardes .With et middlewares .Add), dans l'ordre d'exécution.
        /// </summary>
        IReadOnlyList<Type> MiddlewareTypes { get; }

        /// <summary>
        /// Types concrets des hooks : OnSuccess, puis OnResult, puis OnFailure.
        /// </summary>
        IReadOnlyList<Type> HookTypes { get; }
    }
}
