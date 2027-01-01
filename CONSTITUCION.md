# Constitución — File Manager

> Reglas que solo obligan a **File Manager**. Amplía la constitución común del submódulo
> [`constitution/`](constitution/README.md); solo la contradice donde lo dice expresamente, como
> excepción ([General §10](constitution/CONSTITUCION-GENERAL.md)).
>
> Hasta el 2027-01-01 estas reglas estaban en la constitución común (Mobile §12).
>
> **Última actualización: 2027-01-01**

---

## 1. Tamaño del DEX: se mide en cada versión

*(Josep, 2026-12-26.)* Está cerca del límite de 10 MB de [Mobile §12](constitution/CONSTITUCION-MOBILE.md)
(20,5 → **9,3 MB** el 2026-12-13) y una biblioteca nueva puede hacerla pasar. En cada versión se suman los
`base/dex/*.dex` del AAB **antes de subirlo**; la cifra se apunta en el CHANGELOG y, si llega a 10 MB,
no se sube hasta bajarla.

## 2. Su clave de firma es la de todas

La clave con la que se firma (`Mobile/Shared/socratic.keystore`, alias `smsforwarder`) es la común del
catálogo ([Mobile §2](constitution/CONSTITUCION-MOBILE.md)): las aplicaciones nuevas eligen en Play «la misma
clave de firma que File Manager». No se cambia nunca.
