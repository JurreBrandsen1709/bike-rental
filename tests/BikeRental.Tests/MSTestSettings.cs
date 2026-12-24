// Every test creates its own BikeRentalApiFactory with its own in-memory database, so tests can run in parallel.
[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]
