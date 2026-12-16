/**
 * @jest-environment jsdom
 */

import { ComposableFactory, NotifyService, ServiceFactory } from '@dative-gpi/bones-ui';
import MockAdapter from 'axios-mock-adapter';
import { computed, isReactive, reactive, ref, shallowRef, watch, type Ref } from 'vue';

import { TestUserDetails } from '../models/testUserDetails';
import { TestUserInfos } from '../models/testUserInfos';

const mock = new MockAdapter(ServiceFactory.http);

let serviceCount = 0;

// A dedicated service (and event topic) per test, so subscriptions do not leak from one test to another
const makeService = () => {
  const type = `composable-factory-${++serviceCount}`;
  const url = `/api/${type}`;
  const one = (id: string) => `${url}/${id}`;
  const service = new ServiceFactory<any, TestUserDetails>(type, TestUserDetails)
    .create(f => f.build(
      f.addNotify(notify => ({ reset: () => notify.notify("reset") })),
      f.addGetMany<any, TestUserInfos, { label?: string }>(url, TestUserInfos),
      f.addGet(one),
      f.addCreate<any>(url),
      f.addUpdate<any>(one),
      f.addRemove(one)
    ));
  return { service, url, one };
};

const flush = () => new Promise(resolve => setTimeout(resolve, 10));

afterEach(() => mock.reset());

describe('subscriptions', () => {
  test('each composable instance subscribes once, whatever the number of calls', async () => {
    const { service, url, one } = makeService();
    mock.onGet(url).reply(200, []);
    mock.onGet(one("1")).reply(200, { id: "1", label: "x" });
    mock.onPost(url).reply(200, { id: "2", label: "y" });
    mock.onPost(one("1")).reply(200, { id: "1", label: "z" });
    const subscribe = jest.spyOn(service, "subscribe");

    const { get } = ComposableFactory.get(service)();
    const { getMany } = ComposableFactory.getMany(service)();
    const { create } = ComposableFactory.create(service)();
    const { update } = ComposableFactory.update(service)();
    const afterSetup = subscribe.mock.calls.length;

    await getMany();
    const afterFirstGetMany = subscribe.mock.calls.length;

    for (let i = 0; i < 3; i++) {
      await get("1");
      await getMany();
      await create({});
      await update("1", {});
    }

    expect(subscribe.mock.calls.length).toBe(afterFirstGetMany);
    expect(afterFirstGetMany - afterSetup).toBe(2); // getMany: "all" and "reset"
  });

  test('get: apply runs once per notification, even after several get', async () => {
    const { service, one } = makeService();
    mock.onGet(one("1")).reply(200, { id: "1", label: "x" });
    mock.onPost(one("1")).reply(200, { id: "1", label: "y" });
    let applied = 0;
    const { get, entity } = ComposableFactory.get(service, () => () => { applied++; })();

    await get("1");
    await get("1");
    await get("1");
    applied = 0;
    await service.update("1", {});

    expect(applied).toBe(1);
    expect(entity.value?.label).toBe("y");
  });

  test('getMany: a reset reloads the list once, with the last arguments', async () => {
    const { service, url } = makeService();
    mock.onGet(new RegExp(`^${url}`)).reply(config => [200, config.url!.endsWith("label=b") ? [{ id: "b", label: "b" }] : []]);
    const { getMany, entities } = ComposableFactory.getMany(service)();

    await getMany({ label: "a" });
    await getMany({ label: "b" });
    mock.resetHistory();
    service.reset();
    await flush();

    expect(mock.history.get.map(request => request.url)).toEqual([`${url}?label=b`]);
    expect(entities.value.map(e => e.id)).toEqual(["b"]);
  });

  test('getMany: subscribes after the first successful fetch, even if an earlier one failed', async () => {
    const { service, url } = makeService();
    mock.onGet(url).replyOnce(500).onGet(url).reply(200, []);
    const { getMany, entities } = ComposableFactory.getMany(service)();

    await expect(getMany()).rejects.toThrow();
    await getMany();
    mock.onPost(url).reply(200, { id: "1", label: "created" });
    await service.create({});

    expect(entities.value.map(e => e.id)).toEqual(["1"]);
  });

  test('getMany: a reset before the first call does nothing', async () => {
    const { service, url } = makeService();
    mock.onGet(url).reply(200, []);
    ComposableFactory.getMany(service)();

    service.reset();
    await flush();

    expect(mock.history.get.length).toBe(0);
  });
});

describe('concurrent calls', () => {
  const delayed = (ms: number, data: any) => () => new Promise<[number, any]>(resolve => setTimeout(() => resolve([200, data]), ms));

  test('getMany: a call cancels the previous one, and the last call wins', async () => {
    const { service, url } = makeService();
    const signals: AbortSignal[] = [];
    mock.onGet(new RegExp(`^${url}`)).reply(config => {
      signals.push(config.signal as AbortSignal);
      const slow = config.url!.endsWith("label=a");
      return delayed(slow ? 50 : 5, [{ id: slow ? "a" : "b", label: "" }])();
    });
    const { getMany, entities, fetching } = ComposableFactory.getMany(service)();

    const first = getMany({ label: "a" });
    const second = getMany({ label: "b" });
    await expect(first).resolves.toBe(entities);
    await second;
    await new Promise(resolve => setTimeout(resolve, 60));

    expect(signals.map(signal => signal.aborted)).toEqual([true, false]);
    expect(entities.value.map(e => e.id)).toEqual(["b"]);
    expect(fetching.value).toBe(false);
  });

  test('get: a call cancels the previous one, and the last call wins', async () => {
    const { service, one } = makeService();
    const signals: AbortSignal[] = [];
    mock.onGet(new RegExp(`^${one("")}`)).reply(config => {
      signals.push(config.signal as AbortSignal);
      const slow = config.url!.endsWith("/1");
      return delayed(slow ? 50 : 5, { id: slow ? "1" : "2", label: "" })();
    });
    const { get, entity, getting } = ComposableFactory.get(service)();

    const first = get("1");
    const second = get("2");
    await expect(first).resolves.toBe(entity);
    await second;
    await new Promise(resolve => setTimeout(resolve, 60));

    expect(signals.map(signal => signal.aborted)).toEqual([true, false]);
    expect(entity.value?.id).toBe("2");
    expect(getting.value).toBe(false);
  });

  test('custom: the last call wins', async () => {
    const wait = (ms: number, value: string) => new Promise<string>(resolve => setTimeout(() => resolve(value), ms));
    const { fetch, entity } = ComposableFactory.custom((ms: number, value: string) => wait(ms, value))();

    await Promise.all([fetch(50, "first"), fetch(5, "second")]);

    expect(entity.value).toBe("second");
  });
});

describe('return values', () => {
  test('create and update return their ref, as declared', async () => {
    const { service, url, one } = makeService();
    mock.onPost(url).reply(200, { id: "1", label: "created" });
    mock.onPost(one("1")).reply(200, { id: "1", label: "updated" });
    const { create, created } = ComposableFactory.create(service)();
    const { update, updated } = ComposableFactory.update(service)();

    expect(await create({})).toBe(created);
    expect(await update("1", {})).toBe(updated);
    expect(updated.value?.label).toBe("updated");
  });
});

describe('getMany filter', () => {
  // null is how an application says "no value": no filter, as with undefined
  test('null is no filter: the URL without parameters', async () => {
    const { service, url } = makeService();
    mock.onGet(url).reply(200, [{ id: "1", label: "x" }]);
    const { getMany, entities } = ComposableFactory.getMany(service)();

    await getMany(null);

    expect(mock.history.get.map(request => [request.url, request.params])).toEqual([[url, undefined]]);
    expect(entities.value.map(entity => entity.id)).toEqual(["1"]);
  });

  test('null is no filter with getAsPost: a GET, not a POST without body', async () => {
    const { service, url } = makeService();
    mock.onGet(url).reply(200, []);
    ServiceFactory.getAsPost = true;
    try {
      await ComposableFactory.getMany(service)().getMany(null);
    }
    finally {
      ServiceFactory.getAsPost = false;
    }

    expect(mock.history.post).toEqual([]);
    expect(mock.history.get.map(request => request.url)).toEqual([url]);
  });
});

const labels = (entities: Ref<TestUserInfos[]>) => entities.value.map(entity => entity.label);

describe('getMany list', () => {
  // The list holds "a" (id 1) and "b" (id 2)
  const makeListService = () => {
    const { service, url, one } = makeService();
    mock.onGet(url).reply(200, [{ id: "1", label: "a" }, { id: "2", label: "b" }]);
    mock.onPost(url).reply(200, { id: "3", label: "c" });
    mock.onPost(one("1")).reply(200, { id: "1", label: "updated" });
    mock.onDelete(one("1")).reply(200);
    return service;
  };

  test('neither the array nor the entities are reactive', async () => {
    const { getMany, entities } = ComposableFactory.getMany(makeListService())();

    await expect(getMany()).resolves.toBe(entities);

    expect(labels(entities)).toEqual(["a", "b"]);
    expect([entities.value, ...entities.value].some(isReactive)).toBe(false);
  });

  const notifications: [string, (service: ReturnType<typeof makeListService>) => Promise<any>, string[]][] = [
    ["add", service => service.create({}), ["a", "b", "c"]],
    ["update", service => service.update("1", {}), ["updated", "b"]],
    ["delete", service => service.remove("1"), ["b"]]
  ];

  test.each(notifications)('%s assigns a new array, where the other entities keep their reference', async (_event, notify, expected) => {
    const service = makeListService();
    const { getMany, entities } = ComposableFactory.getMany(service)();
    await getMany();
    const computedLabels = computed(() => labels(entities));
    const onReplaced = jest.fn();
    watch(entities, onReplaced, { flush: "sync" });
    const array = entities.value;
    const others = array.filter(entity => expected.includes(entity.label));
    expect(computedLabels.value).toEqual(["a", "b"]);

    await notify(service);

    expect(entities.value).not.toBe(array);
    expect(array.map(entity => entity.label)).toEqual(["a", "b"]);
    expect(onReplaced).toHaveBeenCalledTimes(1);
    expect(computedLabels.value).toEqual(expected);
    others.forEach(other => expect(entities.value).toContain(other));
    expect(entities.value.some(isReactive)).toBe(false);
  });

  test('customGetMany: the same list', async () => {
    const service = makeListService();
    const { getMany, entities } = ComposableFactory.customGetMany(service, () => service.getMany())();
    await getMany();
    const array = entities.value;

    await service.create({});

    expect(isReactive(array)).toBe(false);
    expect(entities.value).not.toBe(array);
    expect(labels(entities)).toEqual(["a", "b", "c"]);
  });

  test('apply: an entity changed in place is not seen, a replaced one is', async () => {
    let applied!: Ref<TestUserInfos[]>;
    const { getMany, entities } = ComposableFactory.getMany(makeListService(), () => list => { applied = list; })();
    await getMany();
    const computedLabels = computed(() => labels(entities));
    expect(computedLabels.value).toEqual(["a", "b"]);

    applied.value[0].label = "in place";
    expect(computedLabels.value).toEqual(["a", "b"]);

    applied.value = applied.value.map(entity => entity.id === "1" ? { ...entity, label: "replaced" } : entity);
    expect(computedLabels.value).toEqual(["replaced", "b"]);
  });

  test('a caller can make the entities reactive', async () => {
    const service = makeListService();
    const { getMany, entities } = ComposableFactory.getMany(service)();
    const reactiveEntities = computed(() => reactive(entities.value));
    const computedLabels = computed(() => labels(reactiveEntities));
    await getMany();
    expect(computedLabels.value).toEqual(["a", "b"]);

    reactiveEntities.value[1].label = "changed";
    expect(computedLabels.value).toEqual(["a", "changed"]);

    await service.update("1", {});
    expect(computedLabels.value).toEqual(["updated", "changed"]);
  });
});

describe('syncRef', () => {
  type Case = [name: string, notify: (service: NotifyService<TestUserDetails>) => void, expected: string[]];

  const user = (id: string, label: string) => new TestUserDetails({ id, label });

  // Every case of onCollectionChanged, for a list that holds "a" (id 1) and "b" (id 2) and a filter that refuses "out"
  const cases: Case[] = [
    ...(["add", "update"] as const).flatMap((event): Case[] => [
      [`${event} an unknown entity`, service => service.notify(event, user("3", "c")), ["a", "b", "c"]],
      [`${event} a known entity`, service => service.notify(event, user("1", "new")), ["new", "b"]],
      [`${event} an unknown entity refused by the filter`, service => service.notify(event, user("3", "out")), ["a", "b"]],
      [`${event} a known entity refused by the filter`, service => service.notify(event, user("1", "out")), ["b"]]
    ]),
    ["delete a known entity", service => service.notify("delete", "1"), ["b"]],
    ["delete an unknown entity", service => service.notify("delete", "3"), ["a", "b"]]
  ];

  const syncedList = (makeRef: (array: TestUserInfos[]) => Ref<TestUserInfos[]>) => {
    const service = new NotifyService<TestUserDetails>(`sync-ref-${++serviceCount}`);
    const entities = makeRef([user("1", "a"), user("2", "b")]);
    ComposableFactory.syncRef<TestUserDetails, TestUserInfos>(service)().sync(entities, null, el => el.label !== "out");
    return { service, entities, array: entities.value };
  };

  test.each(cases)('a ref changes its array in place: %s', (_name, notify, expected) => {
    const { service, entities, array } = syncedList(ref);

    notify(service);

    expect(labels(entities)).toEqual(expected);
    expect(entities.value).toBe(array);
  });

  test.each(cases)('a shallowRef gets a new array, unless nothing changes: %s', (_name, notify, expected) => {
    const { service, entities, array } = syncedList(shallowRef);
    const computedLabels = computed(() => labels(entities));
    expect(computedLabels.value).toEqual(["a", "b"]);

    notify(service);

    expect(computedLabels.value).toEqual(expected);
    expect(entities.value === array).toBe(expected.join() === "a,b");
    expect(array.map(entity => entity.label)).toEqual(["a", "b"]);
    expect(entities.value).toContain(array[1]);
  });
});
