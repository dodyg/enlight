# Module packages and course opening

H02. Code is in [Plugin.Hosting](../src/Enlight.Plugin.Hosting).

## Package

A ZIP named `*.enlplugin`, at most 64 MiB expanded and 1,000 files, with no directory entries or links.

| Entry | Content |
| --- | --- |
| `manifest.json` | The [manifest](../src/Enlight.Plugin.Abstractions/plugin-manifest.schema.json). |
| `checksums.json` | `{"files":[{"path":"…","size":0,"sha256":"…"}]}` for every other file except the signature. |
| `signature.sig` | ECDSA with SHA-256 over the bytes of `checksums.json`, in .NET's default fixed-length form. |

A project pins the SHA-256 of `checksums.json`. A key is accepted for one publisher name and verifies only packages of that publisher. No key ships with Enlight and there is no signing authority yet. Unsigned packages, and packages of publishers without a key here, load only in developer mode, never in a release build.

A dependency asks for an exact version or `^x.y.z`.

## Opening a course

Resolution uses only what the project pins and enables, including dependencies. A module with a problem is left out with everything that needs it, and each problem carries the chain to its cause.

| Mode | When | Modules |
| --- | --- | --- |
| Restricted | The course is not trusted on this device. | None run. |
| Safe | Trusted, safe mode asked for. | Optional modules stay off. |
| Trusted | Trusted. | The resolved ones, dependencies first. |

Device rules (denied modules, publisher keys, developer mode, trusted courses) are kept in one device-local file. Trust is bound to the course folder, its ID and its enabled pins.

Package code does not run yet: H03 adds the worker. It has to verify a package again against its digest when it reads the code.
