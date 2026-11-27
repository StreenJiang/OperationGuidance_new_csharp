using Xunit;

namespace OperationGuidance_new.Tests.Support {
    public static class StaTestRunner {
        public static void Run(Action action) {
            Exception? error = null;
            Thread thread = new(() => {
                try { action(); } catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new AggregateException(error);
        }
    }
}
