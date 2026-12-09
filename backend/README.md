# Task Manager Backend (.NET 10)

This project is updated to .NET 10.

## Run

```[..](..)
cd backend
dotnet restore
dotnet run
```

## Endpoint

GET /

Returns: Task Manager API running on .NET 10 🚀

## Users and task ownership

Every `/api/tasks` request must say who is calling with an `X-User-Id` header
(1-64 letters, digits, `_`, `.`, `@` or `-`). Without a valid one the API returns
**401** `{ "code": "UNAUTHENTICATED" }`.

- A new task belongs to the user who created it (`ownerId` in responses). Any `ownerId`
  sent in a request body is ignored.
- Anyone can read tasks. Only the owner can update, complete (bulk status) or delete a task.
  Anyone else gets **403** `{ "code": "NOT_TASK_OWNER" }`. In a bulk update, one task you
  don't own fails the whole request with 403.
- The header is read in one place, `Auth/UserHeaderAuthenticationHandler.cs`, and the
  ownership rule lives in `Auth/TaskOwnership.cs`. Moving to real authentication (such as JWT)
  means replacing only the handler.

The seed data belongs to `alice` (plus one task owned by `bob`). The frontend acts as `alice`
(`environment.ts` → `userId`).

> Upgrading an existing local database: `EnsureCreated` does not add the new `OwnerId`
> column, so delete `Data/appdb.db*` once. It is recreated and seeded on the next run.
