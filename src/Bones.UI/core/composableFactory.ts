import { type Ref, onUnmounted, ref, computed } from "vue";

import { FilterFactory } from "./filterFactory";
import type { INotifyService } from "../abstractions";
import { onCollectionChanged, onEntityChanged } from "../tools";

export class ComposableFactory {
    public static get<TDetails>(service: { get(id: string): Promise<TDetails> } & INotifyService<TDetails>, applyFactory?: () => (entity: Ref<TDetails>) => void) {
        return ComposableFactory.customGet(service, service.get, applyFactory);
    }

    public static getMany<TDetails extends TInfos, TInfos, TFilter>(service: { getMany(filter?: TFilter): Promise<TInfos[]> } & INotifyService<TDetails>, applyFactory?: () => (entities: Ref<TInfos[]>) => void) {
        return ComposableFactory.customGetMany(service, service.getMany, applyFactory);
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

            const fetch = async (...args: TArgs) => {
                _pending.value++;
                try {
                    entity.value = await method(...args);
                    if (apply) apply(entity as Ref<TDetails>);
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

            subscribersIds.push(service.subscribe("all", onEntityChanged(entity, apply)));

            const get = async (...args: TArgs) => {
                _pending.value++;
                try {
                    entity.value = await method(...args);
                    if (apply) apply(entity as Ref<TDetails>);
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

    public static customGetMany<TDetails extends TInfos, TInfos, TArgs extends any[]>(service: INotifyService<TDetails>, method: (...args: TArgs) => Promise<TInfos[]>, applyFactory?: () => (entities: Ref<TInfos[]>) => void) {
        return () => {
            const apply = applyFactory ? applyFactory() : () => { };
            let subscribersIds: number[] = [];

            onUnmounted(() => {
                subscribersIds.forEach(id => service.unsubscribe(id));
                subscribersIds = [];
            });

            const _pending = ref(0);
            const fetching = computed(() => _pending.value > 0);
            const _entities = ref<TInfos[]>([]) as Ref<TInfos[]>;
            let lastArgs: TArgs | null = null;

            const fetch = async (args: TArgs) => {
                _pending.value++;
                try {
                    _entities.value = await method(...args);
                    if (apply) apply(_entities)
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

                return updated.value as Ref<TDetails>;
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

            const sync = <TFilter>(entities: TInfos[], filter?: TFilter, customFilter?: (el: TDetails) => boolean) => {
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

            const sync = <TFilter>(entities: Ref<TInfos[]>, filter?: TFilter, customFilter?: (el: TDetails) => boolean) => {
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