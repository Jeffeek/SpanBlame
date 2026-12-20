---
name: Bug Report
about: Report a bug to help us improve SpanBlame
title: '[BUG] '
labels: 'bug'
assignees: ''

---

## Bug Description
A clear and concise description of the bug.

## To Reproduce
Minimal code example that reproduces the issue:

```csharp
// Your code that triggers the bug
```

**Steps**:
1. Run the code above
2. Observe the behavior
3. See error/unexpected result

## Expected Behavior
A clear description of what you expected to happen.

## Actual Behavior
What actually happened instead.

## Environment
**SpanBlame Version**: [e.g., 0.1.0]
**Target Framework**: [e.g., net10.0, net11.0]
**.NET SDK Version**: [e.g., 11.0.100]
**Operating System**: [e.g., Windows 11, Ubuntu 22.04, macOS 14]
**Runtime**: [e.g., CoreCLR, NativeAOT]

## Stack Trace
If applicable, include the full stack trace:

```
System.InvalidOperationException: ...
   at SpanBlame...
   at MyApp.ProcessAsync(...)
```

## Additional Context

### Frequency
- [ ] Happens every time
- [ ] Happens intermittently (race condition?)
- [ ] Happens only under specific conditions

### Impact
- [ ] Blocks development
- [ ] Production issue
- [ ] Performance degradation
- [ ] Minor inconvenience

### Workaround
If you found a workaround, please share it here to help others.

## Checklist
- [ ] I have searched existing issues to ensure this is not a duplicate
- [ ] I have provided a minimal code example that reproduces the issue
- [ ] I have included my environment details (.NET version, OS, SpanBlame version)
- [ ] I have included stack traces if applicable
