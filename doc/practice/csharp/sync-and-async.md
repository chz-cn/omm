---
title: Synchronous and asynchronous APIs
---

Keep synchronous APIs synchronous. Do not block on an asynchronous call
with `Task.Delay (...).GetAwaiter ().GetResult ()`, `.Result`, or `.Wait ()`;
that is fake async and adds thread-pool and deadlock risk for no benefit.
When a synchronous operation must wait, use a blocking primitive such as
`Thread.Sleep` and keep the delay logic explicit. Add `async` or `Task`
signatures only when the whole call chain can await them.
