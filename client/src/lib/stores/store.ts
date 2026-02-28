import { createContext } from "react";
import CounterStore from "./counterStore";
import { UiStore } from "./uiStore";
import { PostStore } from "./postStore";

interface Store {
    counterStore: CounterStore
    uiStore: UiStore
    postStore: PostStore
}

export const store: Store = {
    counterStore: new CounterStore(),
    uiStore: new UiStore(),
    postStore: new PostStore()
}

export const StoreContext = createContext(store);