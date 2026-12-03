/**
 * @jest-environment jsdom
 */

import { ComposableFactory, ServiceFactory } from '@dative-gpi/bones-ui';
import MockAdapter from 'axios-mock-adapter';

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
      f.addUpdate<any>(one)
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
