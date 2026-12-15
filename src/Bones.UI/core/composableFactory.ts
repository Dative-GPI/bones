import { type Ref, type ShallowRef, onUnmounted, ref, shallowRef, computed } from "vue";

import { FilterFactory } from "./filterFactory";
import type { INotifyService } from "../abstractions";
import { onCollectionChanged, onEntityChanged } from "../tools";

export class ComposableFactory {
    public static get<TDetails>(service: { get(id: string, controller?: AbortController): Promise<TDetails> } & INotifyService<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return ComposableFactory.createGet<TDetails, [id: string]>(service, (args, controller) => service.get(args[0], controller), applyFactory);
    }

    public static getMany<TDetails extends TInfos, TInfos, TFilter>(service: { getMany(filter?: TFilter | null, controller?: AbortController): Promise<TInfos[]> } & INotifyService<TDetails>, applyFactory?: () => (entities: ShallowRef<TInfos[]>) => void) {
        return ComposableFactory.createGetMany<TDetails, TInfos, [filter?: TFilter | null]>(service, (args, controller) => service.getMany(args[0], controller), applyFactory);
    }

    public static create<TCreateDTO, TDetails>(service: { create(payload: TCreateDTO): Promise<TDetails> } & INotifyService<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return ComposableFactory.customCreate(service, service.create, applyFactory);
    }

    public static update<TUpdateDTO, TDetails>(service: { update(id: string, payload: TUpdateDTO): Promise<TDetails> } & INotifyService<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return ComposableFactory.customUpdate(service, service.update, applyFactory);
    }

    public static remove(service: { remove(id: string): Promise<void> }) {
        return ComposableFactory.customRemove(service.remove);
    }

    public static custom<TDetails, TArgs extends any[]>(method: (...args: TArgs) => Promise<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return () => {
            const apply = applyFactory ? applyFactory() : () => { };

            const _pending = ref(0);
            const fetching = computed(() => _pending.value > 0);
            const entity = ref<TDetails | null>(null) as Ref<TDetails | null>;
            let lastCall = 0;

            const fetch = async (...args: TArgs) => {
                const call = ++lastCall;
                _pending.value++;
                try {
                    const result = await method(...args);
                    // A later call has been made meanwhile: its result wins
                    if (call === lastCall) {
                        entity.value = result;
                        if (apply) apply(entity as Ref<TDetails>);
                    }
                }
                finally {
                    _pending.value--;
                }

                return entity;
            }

            return {
                fetching: fetching,
                fetch,
                entity: entity
            }
        }
    }


    public static subscribe<TDetails>(service: INotifyService<TDetails>) {
        return () => {
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const subscribe: INotifyService<TDetails>["subscribe"] = (ev: any, callback: any) => {
                const subscriberId = service.subscribe(ev, callback);
                subscribersIds.push(subscriberId);
                return subscriberId;
            }

            return {
                subscribe
            }
        }
    }


    public static customGet<TDetails, TArgs extends any[]>(service: INotifyService<TDetails>, method: (...args: TArgs) => Promise<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return ComposableFactory.createGet<TDetails, TArgs>(service, args => method(...args), applyFactory);
    }

    /**
     * Shared by `get` and `customGet`. Each call creates an AbortController and aborts the one of the previous call;
     * only the last call updates the entity (`current === controller`): to load two entities at the same time, use two
     * instances of the composable.
     *
     * `method` is an adapter, not the service method: it receives the call's arguments and the controller, and decides
     * what to do with the controller. `get` passes it to `service.get`, so the previous HTTP request is cancelled;
     * `customGet` drops it, since a custom method takes no controller: the previous request runs to the end and its
     * result is ignored.
     */
    private static createGet<TDetails, TArgs extends any[]>(service: INotifyService<TDetails>, method: (args: TArgs, controller: AbortController) => Promise<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return () => {
            const apply = applyFactory ? applyFactory() : () => { };
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const _pending = ref(0);
            const getting = computed(() => _pending.value > 0);
            const entity = ref<TDetails | null>(null) as Ref<TDetails | null>;
            let controller: AbortController | null = null;

            subscribersIds.push(service.subscribe("all", onEntityChanged(entity, apply)));

            const get = async (...args: TArgs) => {
                controller?.abort();
                const current = new AbortController();
                controller = current;

                _pending.value++;
                try {
                    const result = await method(args, current);
                    if (current === controller) {
                        entity.value = result;
                        if (apply) apply(entity as Ref<TDetails>);
                    }
                }
                catch (error) {
                    // Cancelled by a later call, which updates the entity
                    if (!current.signal.aborted) {
                        throw error;
                    }
                }
                finally {
                    _pending.value--;
                }

                return entity;
            }

            return {
                getting: getting,
                get,
                entity: entity
            }
        }
    }

    public static customGetMany<TDetails extends TInfos, TInfos, TArgs extends any[]>(service: INotifyService<TDetails>, method: (...args: TArgs) => Promise<TInfos[]>, applyFactory?: () => (entities: ShallowRef<TInfos[]>) => void) {
        return ComposableFactory.createGetMany<TDetails, TInfos, TArgs>(service, args => method(...args), applyFactory);
    }

    /**
     * Shared by `getMany` and `customGetMany`. Each call creates an AbortController and aborts the one of the previous
     * call; only the last call updates the list (`current === controller`): to load two lists at the same time, use two
     * instances of the composable.
     *
     * `method` is an adapter, not the service method: it receives the call's arguments and the controller, and decides
     * what to do with the controller. `getMany` passes it to `service.getMany`, so the previous HTTP request is
     * cancelled; `customGetMany` drops it, since a custom method takes no controller: the previous request runs to the
     * end and its result is ignored.
     *
     * The list is in a `shallowRef`: Vue only sees the replacement of its array. The entities are not reactive, which
     * would be slow on a long list, and each notification assigns a new array. `apply`, like any code that changes the
     * list, must do the same: put a new entity in a new array (`entities.value = entities.value.map(...)`). Vue would
     * not see an entity or the array changed in place, nor a `sync` on a list inside an entity.
     *
     * To get reactive entities, wrap the list where it is used: `computed(() => reactive(entities.value))`.
     */
    private static createGetMany<TDetails extends TInfos, TInfos, TArgs extends any[]>(service: INotifyService<TDetails>, method: (args: TArgs, controller: AbortController) => Promise<TInfos[]>, applyFactory?: () => (entities: ShallowRef<TInfos[]>) => void) {
        return () => {
            const apply = applyFactory ? applyFactory() : () => { };
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const _pending = ref(0);
            const fetching = computed(() => _pending.value > 0);
            const _entities = shallowRef<TInfos[]>([]);
            let lastArgs: TArgs | null = null;
            let controller: AbortController | null = null;

            const fetch = async (args: TArgs) => {
                controller?.abort();
                const current = new AbortController();
                controller = current;

                _pending.value++;
                try {
                    const entities = await method(args, current);
                    if (current === controller) {
                        _entities.value = entities;
                        if (apply) apply(_entities)
                    }
                }
                catch (error) {
                    // Cancelled by a later call, which updates the list
                    if (!current.signal.aborted) {
                        throw error;
                    }
                }
                finally {
                    _pending.value--;
                }
            }

            let subscribed = false;

            const getMany = async (...args: TArgs) => {
                lastArgs = args;

                await fetch(args);

                // Subscribe once per instance, after the first successful fetch: a reset reloads the list with the last arguments
                if (!subscribed) {
                    subscribed = true;
                    subscribersIds.push(service.subscribe("all", onCollectionChanged(_entities)));
                    subscribersIds.push(service.subscribe("reset", () => {
                        fetch(lastArgs!).catch(error => console.error(error));
                    }));
                }

                return _entities;
            }

            return {
                fetching: fetching,
                getMany,
                entities: _entities
            }
        }
    }

    public static customCreate<TDetails, TArgs extends any[]>(service: INotifyService<TDetails>, method: (...args: TArgs) => Promise<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return () => {
            const apply = applyFactory ? applyFactory() : () => { };
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const creating = ref(false);
            const created = ref<TDetails | null>(null) as Ref<TDetails | null>;

            subscribersIds.push(service.subscribe("all", onEntityChanged(created)));

            const create = async (...args: TArgs) => {
                creating.value = true;
                try {
                    created.value = await method(...args);
                    if (apply) apply(created as Ref<TDetails>);
                }
                finally {
                    creating.value = false;
                }

                return created as Ref<TDetails>;
            }

            return {
                creating: creating,
                create,
                created: created
            }
        }
    }

    public static customUpdate<TDetails, TArgs extends any[]>(service: INotifyService<TDetails>, method: (...args: TArgs) => Promise<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return () => {
            const apply = applyFactory ? applyFactory() : () => { };
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const updating = ref(false);
            const updated = ref<TDetails | null>(null) as Ref<TDetails | null>;

            subscribersIds.push(service.subscribe("all", onEntityChanged(updated)));

            const update = async (...args: TArgs) => {
                updating.value = true;
                try {
                    updated.value = await method(...args);
                    if (apply) apply(updated as Ref<TDetails>);
                }
                finally {
                    updating.value = false;
                }

                return updated as Ref<TDetails>;
            }

            return {
                updating: updating,
                update,
                updated: updated
            }
        }
    }

    public static customRemove<TArgs extends any[]>(method: (...args: TArgs) => Promise<void>) {
        return () => {
            const removing = ref(false);

            const remove = async (...args: TArgs) => {
                removing.value = true;
                try {
                    await method(...args);
                }
                finally {
                    removing.value = false;
                }
            }

            return {
                removing: removing,
                remove
            }
        }
    }

    public static sync<TDetails extends TInfos, TInfos>(service: INotifyService<TDetails>) {
        return () => {
            let subscribersIds: number[] = [];


            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const sync = <TFilter>(entities: TInfos[], filter?: TFilter | null, customFilter?: (el: TDetails) => boolean) => {
                const synceds = ref(entities) as Ref<TInfos[]>;

                const filterMethod = customFilter || (filter ? FilterFactory.create(filter) : (el: TInfos) => true);

                subscribersIds.push(service.subscribe("all", onCollectionChanged(synceds, filterMethod)));

                return synceds;
            }

            return {
                sync
            }
        }
    }

    public static syncRef<TDetails extends TInfos, TInfos>(service: INotifyService<TDetails>) {
        return () => {
            let subscribersIds: number[] = [];


            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const sync = <TFilter>(entities: Ref<TInfos[]>, filter?: TFilter | null, customFilter?: (el: TDetails) => boolean) => {
                const filterMethod = customFilter || (filter ? FilterFactory.create(filter) : (el: TInfos) => true);

                subscribersIds.push(service.subscribe("all", onCollectionChanged(entities, filterMethod)));

                return entities;
            }

            return {
                sync
            }
        }
    }

    public static track<TDetails>(service: INotifyService<TDetails>) {
        return () => {
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const track = (initialValue: TDetails, setter?: ((entity: TDetails) => void)) => {
                const entity = ref(initialValue) as Ref<TDetails>;

                subscribersIds.push(service.subscribe("all", onEntityChanged(entity, (ref) => setter ? setter(ref.value) : null)));

                return entity;
            }

            return {
                track
            }
        }
    }

    public static trackRef<TDetails>(service: INotifyService<TDetails>) {
        return () => {
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const track = (entity: Ref<TDetails>, onChanged?: ((entity: Ref<TDetails>) => void)) => {
                subscribersIds.push(service.subscribe("all", onEntityChanged(entity, onChanged)));

                return entity;
            }

            return {
                track
            }
        }
    }
}