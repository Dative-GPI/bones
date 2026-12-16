/**
 * Signatures of the composables built by ComposableFactory, checked at compile time (`npm run type-check`,
 * run by `npm test`). This file is never executed: it replaces hovering the composables in the editor.
 * When a signature changes on purpose, update the expected type here; otherwise the build fails.
 */
import type { ComputedRef, Ref, ShallowRef } from "vue";
import { expectTypeOf } from "expect-type";

import type { CreateTestUserDTO, TestUserDetails, UpdateTestUserDTO } from "../models/testUserDetails";
import type { TestUserFilter, TestUserInfos } from "../models/testUserInfos";
import {
    useComplexCurrentUser,
    useComplexGetMany,
    useCreateTestUser,
    useCurrentUser,
    useLogin,
    useLogout,
    useRemoveTestUser,
    useTestUser,
    useTestUsers,
    useTestUsersSync,
    useTestUserSubscribe,
    useTestUserTrack,
    useUpdateTestUser
} from "../services/testUserService";

// get: the controller given to the service stays internal, the caller only gives the id
type UseTestUser = ReturnType<typeof useTestUser>;
expectTypeOf<UseTestUser["get"]>().toEqualTypeOf<(id: string) => Promise<Ref<TestUserDetails | null>>>();
expectTypeOf<UseTestUser["entity"]>().toEqualTypeOf<Ref<TestUserDetails | null>>();
expectTypeOf<UseTestUser["getting"]>().toEqualTypeOf<ComputedRef<boolean>>();

// getMany: the filter only, the back filters the list; null, as undefined, is no filter. The entities are not reactive.
type UseTestUsers = ReturnType<typeof useTestUsers>;
expectTypeOf<UseTestUsers["getMany"]>().toEqualTypeOf<(filter?: TestUserFilter | null) => Promise<ShallowRef<TestUserInfos[]>>>();
expectTypeOf<UseTestUsers["entities"]>().toEqualTypeOf<ShallowRef<TestUserInfos[]>>();
expectTypeOf<UseTestUsers["fetching"]>().toEqualTypeOf<ComputedRef<boolean>>();

declare const testUsers: UseTestUsers;
// @ts-expect-error a client-side filter function is no longer accepted
testUsers.getMany({}, (user: TestUserDetails) => true);

// create / update / remove
type UseCreateTestUser = ReturnType<typeof useCreateTestUser>;
expectTypeOf<UseCreateTestUser["create"]>().toEqualTypeOf<(dto: CreateTestUserDTO) => Promise<Ref<TestUserDetails>>>();
expectTypeOf<UseCreateTestUser["created"]>().toEqualTypeOf<Ref<TestUserDetails | null>>();
expectTypeOf<UseCreateTestUser["creating"]>().toEqualTypeOf<Ref<boolean>>();

type UseUpdateTestUser = ReturnType<typeof useUpdateTestUser>;
expectTypeOf<UseUpdateTestUser["update"]>().toEqualTypeOf<(id: string, dto: UpdateTestUserDTO) => Promise<Ref<TestUserDetails>>>();
expectTypeOf<UseUpdateTestUser["updated"]>().toEqualTypeOf<Ref<TestUserDetails | null>>();
expectTypeOf<UseUpdateTestUser["updating"]>().toEqualTypeOf<Ref<boolean>>();

type UseRemoveTestUser = ReturnType<typeof useRemoveTestUser>;
expectTypeOf<UseRemoveTestUser["remove"]>().toEqualTypeOf<(id: string) => Promise<void>>();
expectTypeOf<UseRemoveTestUser["removing"]>().toEqualTypeOf<Ref<boolean>>();

// customGet: the arguments of the custom method, nothing more
type UseCurrentUser = ReturnType<typeof useCurrentUser>;
expectTypeOf<UseCurrentUser["get"]>().toEqualTypeOf<() => Promise<Ref<TestUserDetails | null>>>();

type UseComplexCurrentUser = ReturnType<typeof useComplexCurrentUser>;
expectTypeOf<UseComplexCurrentUser["get"]>().toEqualTypeOf<(p1: string, p2: number) => Promise<Ref<TestUserDetails | null>>>();

// customGetMany on a method made with addCustomCancellable: the caller gives the controller itself
type UseComplexGetMany = ReturnType<typeof useComplexGetMany>;
expectTypeOf<UseComplexGetMany["getMany"]>().toEqualTypeOf<(p1: string, p2: number, controller: AbortController) => Promise<ShallowRef<TestUserDetails[]>>>();
expectTypeOf<UseComplexGetMany["entities"]>().toEqualTypeOf<ShallowRef<TestUserDetails[]>>();

// custom
type UseLogin = ReturnType<typeof useLogin>;
expectTypeOf<UseLogin["fetch"]>().toEqualTypeOf<(d: CreateTestUserDTO) => Promise<Ref<TestUserDetails[] | null>>>();
expectTypeOf<UseLogin["entity"]>().toEqualTypeOf<Ref<TestUserDetails[] | null>>();
expectTypeOf<UseLogin["fetching"]>().toEqualTypeOf<ComputedRef<boolean>>();

type UseLogout = ReturnType<typeof useLogout>;
expectTypeOf<UseLogout["fetch"]>().toEqualTypeOf<() => Promise<Ref<TestUserDetails | null>>>();

// sync / trackRef
type UseTestUsersSync = ReturnType<typeof useTestUsersSync>;
expectTypeOf<UseTestUsersSync["sync"]>().parameter(0).toEqualTypeOf<TestUserInfos[]>();
expectTypeOf<null>().toExtend<Parameters<UseTestUsersSync["sync"]>[1]>();
expectTypeOf<UseTestUsersSync["sync"]>().returns.toEqualTypeOf<Ref<TestUserInfos[]>>();

type UseTestUserTrack = ReturnType<typeof useTestUserTrack>;
expectTypeOf<UseTestUserTrack["track"]>().toEqualTypeOf<(entity: Ref<TestUserDetails>, onChanged?: (entity: Ref<TestUserDetails>) => void) => Ref<TestUserDetails>>();

// subscribe: the callback payload follows the event
declare const subscription: ReturnType<typeof useTestUserSubscribe>;
subscription.subscribe("update", (ev, payload) => {
    expectTypeOf(ev).toEqualTypeOf<"add" | "update">();
    expectTypeOf(payload).toEqualTypeOf<TestUserDetails>();
});
subscription.subscribe("reset", (ev) => {
    expectTypeOf(ev).toEqualTypeOf<"reset">();
});
