using System;

namespace Bones.Flow
{
    /// <summary>
    /// Construit une pipeline sans résultat : les middlewares avec With, le handler avec Add.
    /// </summary>
    public interface IPipelineFactory<TRequest> where TRequest: IRequest
    {
        /// <summary>
        /// Ajoute le handler.
        /// </summary>
        IPipelineFactory<TRequest> Add<TMiddleware>()
            where TMiddleware : IMiddleware<TRequest>;
        IPipelineFactory<TRequest> Add<TMiddleware>(TMiddleware middleware)
            where TMiddleware : IMiddleware<TRequest>;

        /// <summary>
        /// Ajoute un middleware (permissions, contrôles...). La pipeline ne se construit qu'après un Add.
        /// </summary>
        IPendingPipelineFactory<TRequest> With<TMiddleware>()
            where TMiddleware : IMiddleware<TRequest>;
        IPendingPipelineFactory<TRequest> With<TMiddleware>(TMiddleware middleware)
            where TMiddleware : IMiddleware<TRequest>;

        IPipelineFactory<TRequest> OnSuccess<THandler>()
            where THandler: ISuccessHandler<TRequest>;
        IPipelineFactory<TRequest> OnSuccess<THandler>(THandler handler)
            where THandler: ISuccessHandler<TRequest>;
        
        IPipelineFactory<TRequest> OnFailure<THandler>()
            where THandler : IFailureHandler<TRequest>;
        IPipelineFactory<TRequest> OnFailure<THandler>(THandler handler)
            where THandler : IFailureHandler<TRequest>;
        
        IPipeline<TRequest> Build();
    }

    /// <summary>
    /// Pipeline sans résultat en attente de son handler : pas de Build avant un Add.
    /// Add et With sont redéclarés plutôt qu'hérités : IPipelineFactory doit garder son propre Add,
    /// avec le même type de retour, sinon les paquets déjà compilés échouent à l'exécution.
    /// </summary>
    public interface IPendingPipelineFactory<TRequest> where TRequest: IRequest
    {
        /// <summary>
        /// Ajoute le handler.
        /// </summary>
        IPipelineFactory<TRequest> Add<TMiddleware>()
            where TMiddleware : IMiddleware<TRequest>;
        IPipelineFactory<TRequest> Add<TMiddleware>(TMiddleware middleware)
            where TMiddleware : IMiddleware<TRequest>;

        /// <summary>
        /// Ajoute un middleware (permissions, contrôles...). La pipeline ne se construit qu'après un Add.
        /// </summary>
        IPendingPipelineFactory<TRequest> With<TMiddleware>()
            where TMiddleware : IMiddleware<TRequest>;
        IPendingPipelineFactory<TRequest> With<TMiddleware>(TMiddleware middleware)
            where TMiddleware : IMiddleware<TRequest>;
    }

    /// <summary>
    /// Construit une pipeline avec résultat : les middlewares avec With, le handler avec Add.
    /// </summary>
    public interface IPipelineFactory<TRequest, TResult> where TRequest: IRequest<TResult>
    {
        /// <summary>
        /// Ajoute le handler, ou un middleware qui lit le résultat du handler.
        /// </summary>
        IBuildablePipelineFactory<TRequest, TResult> Add<TMiddleware>()
            where TMiddleware : IMiddleware<TRequest, TResult>;
        IBuildablePipelineFactory<TRequest, TResult> Add<TMiddleware>(TMiddleware middleware)
            where TMiddleware : IMiddleware<TRequest, TResult>;

        /// <summary>
        /// Ajoute un middleware (permissions, contrôles...). La pipeline ne se construit qu'après un Add.
        /// </summary>
        IPipelineFactory<TRequest, TResult> With<TMiddleware>()
            where TMiddleware : IMiddleware<TRequest>;
        IPipelineFactory<TRequest, TResult> With<TMiddleware>(TMiddleware middleware)
            where TMiddleware : IMiddleware<TRequest>;
    }

    public interface IBuildablePipelineFactory<TRequest, TResult> : IPipelineFactory<TRequest, TResult>
        where TRequest : IRequest<TResult>
    {
        IBuildablePipelineFactory<TRequest, TResult> OnSuccess<THandler>()
            where THandler : ISuccessHandler<TRequest>;

        IBuildablePipelineFactory<TRequest, TResult> OnResult<THandler>()
            where THandler : ISuccessHandler<TRequest, TResult>;
    
        IBuildablePipelineFactory<TRequest, TResult> OnFailure<THandler>()
            where THandler : IFailureHandler<TRequest>;

        IPipeline<TRequest, TResult> Build();
    }
}