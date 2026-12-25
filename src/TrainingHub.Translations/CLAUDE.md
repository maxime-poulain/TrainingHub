# Translations

Load **traininghub-ui**, with all its references, before you answer a question about a resource
family here, review one or change one.

- Every family has a neutral English `.resx`, a `.fr.resx` and a `.ru.resx`. A key exists in all
  three, with the same name (`EveryCultureResource_CarriesExactlyTheDefaultsKeys`).
- Write whole sentences, never fragments to concatenate. A key a source file asks for exists in its
  family (`EveryKeyAScreenAsks_ExistsInItsFamily`).
- Account text belongs to `AccountResources`, domain error sentences to `DomainErrorResources`,
  keyed by the domain's error code (ADR 0089, ADR 0158). The neutral entry repeats the domain's
  sentence word for word, because the API finds the translation by it (ADR 0218).
- This project references nothing, and no inner layer references it (ADR 0088).
- French and Russian are real translations in the product's register, never a copy of the English.
