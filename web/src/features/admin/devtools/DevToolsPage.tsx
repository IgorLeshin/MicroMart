import { useState, type FormEvent } from 'react';
import {
  useFakeProvider,
  useSetFakeProvider,
  type FakeProviderMode,
  type FakeProviderSettings,
} from './useFakeProvider';

// The payment outcome is a test lever around an unchanged domain, not a
// customer action (docs/08, rule 4): it decides what the next charges of
// the saga run into.
const MODES: readonly { mode: FakeProviderMode; hint: string }[] = [
  { mode: 'Succeed', hint: 'every charge and refund succeeds' },
  { mode: 'Decline', hint: 'charges are declined - PaymentFailed' },
  { mode: 'Timeout', hint: 'every attempt outlasts the Polly timeout - PaymentFailed' },
  { mode: 'Random', hint: 'each attempt fails with the failure rate, Polly retries' },
];

export function DevToolsPage() {
  const settings = useFakeProvider();

  return (
    <main className="mx-auto max-w-3xl px-4 py-8">
      <h1 className="text-2xl font-semibold text-slate-900">Dev tools</h1>
      {settings.isPending ? (
        <p role="status">Loading…</p>
      ) : settings.isError ? (
        <p role="alert" className="mt-4 text-red-600">
          {settings.error.message}
        </p>
      ) : settings.data === null ? (
        <p className="mt-4">
          The fake payment provider switch is off in this environment: Payment allows it only
          locally (Payment__FakeProvider__AllowRuntimeOverride).
        </p>
      ) : (
        <>
          {/* from the server, not from the last save: another tab, admin or a
              payment-api restart changes it too */}
          <p role="status" className="mt-4 text-sm text-green-700">
            In effect: {describe(settings.data)}
          </p>
          {/* keyed: a newer read from the server starts the form over */}
          <FakeProviderForm
            key={`${settings.data.mode}:${settings.data.failureRate}`}
            current={settings.data}
          />
        </>
      )}
    </main>
  );
}

function FakeProviderForm({ current }: { current: FakeProviderSettings }) {
  const save = useSetFakeProvider();
  const [mode, setMode] = useState(current.mode);
  const [rate, setRate] = useState(String(current.failureRate));
  const isRandom = mode === 'Random';

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    // The contract requires only mode, but the generated type requires
    // failureRate (it has a default); outside Random it is ignored, so the
    // value in effect goes back unchanged.
    save.mutate({ mode, failureRate: isRandom ? Number(rate) : current.failureRate });
  };

  return (
    <form onSubmit={onSubmit} className="mt-4 space-y-4">
      <fieldset>
        <legend className="font-medium">Fake payment provider</legend>
        <p className="text-sm text-slate-600">
          Applies to charges that start after saving; kept in memory of payment-api and lost on
          restart.
        </p>
        {MODES.map(({ mode: value, hint }) => (
          <div key={value} className="mt-2 flex items-center gap-2">
            <label className="flex items-center gap-2">
              <input
                type="radio"
                name="mode"
                value={value}
                checked={mode === value}
                onChange={() => setMode(value)}
                aria-describedby={`mode-hint-${value}`}
              />
              {value}
            </label>
            <span id={`mode-hint-${value}`} className="text-sm text-slate-500">
              ({hint})
            </span>
          </div>
        ))}
      </fieldset>
      {isRandom && (
        <label className="flex items-center gap-2 text-sm">
          Failure rate
          <input
            type="number"
            min={0}
            max={1}
            step="any"
            value={rate}
            onChange={(e) => setRate(e.target.value)}
            className="w-24 rounded border border-slate-300 px-2 py-1"
          />
        </label>
      )}
      <button
        type="submit"
        disabled={save.isPending || (isRandom && rate === '')}
        className="rounded bg-blue-600 px-4 py-2 text-sm text-white disabled:opacity-50"
      >
        Save
      </button>
      {save.isError && (
        <p role="alert" className="text-sm text-red-600">
          {save.error.message}
        </p>
      )}
    </form>
  );
}

function describe({ mode, failureRate }: FakeProviderSettings): string {
  return mode === 'Random' ? `${mode} (failure rate ${failureRate})` : mode;
}
