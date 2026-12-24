// Tests share no state, so they can run in parallel.
[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]
