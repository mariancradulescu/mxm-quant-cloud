"""Independent exact rational emulation of finite System.Decimal arithmetic.
No money tolerance, clamping, or change to the protected ledger.
"""
from decimal import Decimal
from fractions import Fraction
MAX_COEFFICIENT=(1<<96)-1
POWERS=[10**i for i in range(29)]
VERSION="MXM_DOTNET_DECIMAL96_MONETARY_ARITHMETIC_V1"
def decimal96(value):
    value=Fraction(value);negative=value<0
    numerator=abs(value.numerator);denominator=value.denominator
    for scale in range(28,-1,-1):
        coefficient,remainder=divmod(numerator*POWERS[scale],denominator)
        twice=remainder*2
        if twice>denominator or twice==denominator and coefficient%2:coefficient+=1
        if coefficient<=MAX_COEFFICIENT:
            digits=tuple(map(int,str(coefficient)))
            return Decimal((int(negative),digits,-scale))
    raise OverflowError("DECIMAL96_OVERFLOW")
def add(a,b):return decimal96(Fraction(a)+Fraction(b))
def sub(a,b):return decimal96(Fraction(a)-Fraction(b))
def mul(a,b):return decimal96(Fraction(a)*Fraction(b))
def div(a,b):return decimal96(Fraction(a)/Fraction(b))
def total(values):
    result=Decimal(0)
    for value in values:result=add(result,value)
    return result
