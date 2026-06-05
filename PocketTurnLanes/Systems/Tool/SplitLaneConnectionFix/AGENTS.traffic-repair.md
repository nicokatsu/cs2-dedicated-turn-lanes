# Post-apply Traffic repair

Repair connections between the original outer segment and the replaced pocket after road construction succeeds. Use Traffic's source-keyed overrides and preserve other approaches. Keep persistent writes out of preview.

Give Traffic lane generation a chance to consume the pre-lane override before verifying generated connectors. Check failed materialization and retry reasons in the repair log.

Center repair writes a Traffic override for the current approach. A center skip must still allow outer repair. Keep direct connector edits out of the pre-lane writer.

Prepare the center plan once and use it as downstream turn evidence for outer mapping. Write center first, then the unified outer plan. Balanced construction restores the far snapshot first. A skipped or failed center write does not invalidate a supported outer repair.

Validate the owner node, affected edges, composition lane indices and admissible methods before each persistent write. Replace only the source keys that survive validation, including during far restore. Keep unrelated user overrides.
