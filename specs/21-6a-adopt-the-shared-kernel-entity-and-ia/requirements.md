# Requirements

- REQ-1 (ubiquitous): The identity domain shall declare no base type or marker interface of its own for entities or aggregate roots.
- REQ-2 (ubiquitous): The identity domain shall implement UserProfile as a TSQR.Common Entity of UserProfileId that implements the TSQR.Common IAggregateRoot.
- REQ-3 (ubiquitous): The identity domain shall implement Role as a TSQR.Common Entity of RoleId that implements the TSQR.Common IAggregateRoot.
- REQ-4 (ubiquitous): The identity domain shall implement PendingEmailChange as a TSQR.Common Entity of string that implements the TSQR.Common IAggregateRoot.
- REQ-5 (event): When two entities of the same type have the same id, the identity domain shall treat them as equal.
- REQ-6 (event): When an entity is rehydrated from stored values, the identity domain shall restore all stored values without validating them.
- REQ-7 (event): When an entity is created through its Create factory, the identity domain shall apply the validation rules that applied before this change.
- REQ-8 (event): When the identity service reads or writes a profile, role or pending email change, the identity service shall return the same ids and responses as before this change.
