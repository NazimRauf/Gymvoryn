# New computer recovery

The envelope uses a random data key wrapped independently to a worker RSA key and a recovery RSA key (OAEP-SHA256, at least 3072-bit keys). A machine certificate in the current user's certificate store is used by the implemented wrapper reader. A recovery wrapper is intended for a separately controlled custodian; the branch API currently requires its configured active key to open on the worker, so the cross-computer custody workflow is not complete or qualified.

Do not export or clone a non-exportable Windows installation private key. Reauthorize the new installation under existing activation and commercial licensing controls, replace local device credentials, and reconcile current cloud state. The encrypted archive alone cannot authorize a new installation. Loss of both usable wrappers can make a backup unrecoverable. No new-computer recovery test has been run.
