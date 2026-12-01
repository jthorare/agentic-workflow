# Sindri profile reference

The profile reference is [`docs/csharp/sindri-profile.md`](../csharp/sindri-profile.md): every key of `profile.yaml` and
`repos/<repo>.yaml`, its type, default and meaning. `scripts/tests/check-profile-doc.test.sh` fails when a key in the
schema is missing from it. The context engine's section is described in [context.md](context.md).

Edits apply on save: the running Sindri reads the live file, so a valid change takes effect at once. There is no approval step; `sindri profile approve` only prints `removed: edits apply on save`.

## Home ranking keys

`home.rank.weights.<reason>` sets how much a row reason counts when the Home list breaks a tie in blocks. Each value is a whole number from 0 to 9. A reason you leave out keeps its default, and a value out of range or an unknown reason is a profile error that names the key.

```yaml
home:
  rank:
    weights:
      dm: 9
```

The key table is in [`docs/csharp/sindri-profile.md`](../csharp/sindri-profile.md) under `home`, and [home.md](home.md) explains how the weight enters the order.
