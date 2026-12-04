# Reconstructible native monetary sufficient statistics

The operational economic context additionally rebuilds a new, explicit set of monetary
statistics from returned native opening/closing deals, historical-order filled volumes
and actual History settlements. No original risk R, lost prediction or missed opportunity
is inferred. Position/order/deal identifiers, opening-side volume and closing-side volume,
native settlement times and gross + commissions + swap = net must reconcile.

Only fully closed, volume-matched witnessed episodes with one unambiguous legitimate
MXM opening-family identifier are attributed. The identifier convention is
MXM1;family=<existing Core family>, in Comment, with a normal MXM/ order label.
The component only READS this identification convention; it does not place marker trades
or orders to store state. Old or incomplete/unidentified episodes remain unattributed.
Actual native collection access and complete lifetime coverage remain distinct questions.

Per symbol/family/side it recomputes count, native gross/net totals, mean net per opening
unit and the corresponding observed 28-day mean. A missing recent sample stays null.
Those are observed execution statistics, not an expected return for current positions or
a certificate of future edge. Non-executed opportunity learning and the old adaptive model
remain unqualified. This is a new reconstructible definition, not an exact restoration
claim about an unavailable original state.

The source is acquired through the existing native account acquisition boundary.
Indices over position/order/deal identifiers avoid nested full-history scans.
Fresh-process and reordered-source tests compare exact monetary statistics; contradictory,
unlinked, future or partially observed execution evidence is rejected for attribution.

The historical streaming research build now pins its checkpoint IO patch revision to the
independently accepted 500cd3eb9f495e3d8e947c09ad9705158ddda558. It must not silently overlay
new economic-mode dependencies onto an old authentic economic engine. The wrapper revision,
frozen IO revision and built-source manifest remain separately recorded.
