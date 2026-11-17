using System.Collections.Generic;

namespace OptiWin.Ui
{
    /// <summary>
    /// Control templates and icon outlines, kept as text so the app needs no build step beyond the
    /// C# compiler. Colours are looked up by name at run time (DynamicResource), which is what
    /// lets the whole window follow the Windows light/dark setting live.
    /// </summary>
    public static class Xaml
    {
        public const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <!-- Keyboard focus: the same clear outline everywhere. -->
  <Style x:Key='Focus'>
    <Setter Property='Control.Template'>
      <Setter.Value>
        <ControlTemplate>
          <Rectangle Margin='-3' RadiusX='6' RadiusY='6' StrokeThickness='2' Stroke='{DynamicResource Text}' SnapsToDevicePixels='True'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='FocusRound'>
    <Setter Property='Control.Template'>
      <Setter.Value>
        <ControlTemplate>
          <Rectangle Margin='-3' RadiusX='13' RadiusY='13' StrokeThickness='2' Stroke='{DynamicResource Text}' SnapsToDevicePixels='True'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Standard button. -->
  <Style x:Key='Btn' TargetType='Button'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Background' Value='{DynamicResource Layer}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource Stroke}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Padding' Value='12,5,12,6'/>
    <Setter Property='MinHeight' Value='32'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid>
            <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='4' SnapsToDevicePixels='True'/>
            <Border x:Name='tint' Background='{DynamicResource Text}' CornerRadius='4' Opacity='0'/>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='tint' Property='Opacity' Value='0.06'/>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='tint' Property='Opacity' Value='0.11'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter Property='Opacity' Value='0.5'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- The one accent-coloured action on a screen. -->
  <Style x:Key='BtnAccent' TargetType='Button' BasedOn='{StaticResource Btn}'>
    <Setter Property='Foreground' Value='{DynamicResource OnAccent}'/>
    <Setter Property='Background' Value='{DynamicResource Accent}'/>
    <Setter Property='BorderBrush' Value='Transparent'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
  </Style>

  <Style x:Key='BtnBig' TargetType='Button' BasedOn='{StaticResource BtnAccent}'>
    <Setter Property='Padding' Value='20,8,20,9'/>
    <Setter Property='MinHeight' Value='40'/>
    <Setter Property='FontSize' Value='15'/>
  </Style>

  <Style x:Key='BtnDanger' TargetType='Button' BasedOn='{StaticResource Btn}'>
    <Setter Property='Foreground' Value='{DynamicResource Bad}'/>
  </Style>

  <!-- Chrome-less button that tints on hover: chevrons, close, folds. -->
  <Style x:Key='Ghost' TargetType='Button'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='HorizontalContentAlignment' Value='Center'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='Padding' Value='0'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid Background='Transparent'>
            <Border x:Name='tint' CornerRadius='4' Background='{DynamicResource Text}' Opacity='0'/>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='False'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='tint' Property='Opacity' Value='0.06'/>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='tint' Property='Opacity' Value='0.1'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- A button with no visuals of its own: whole rows, mini switches. -->
  <Style x:Key='Plain' TargetType='Button'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='Padding' Value='0'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border Background='Transparent'>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='False'/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Text-only action, in the accent colour. -->
  <Style x:Key='Link' TargetType='Button'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Foreground' Value='{DynamicResource Accent}'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border Background='Transparent' Padding='6,3'>
            <TextBlock x:Name='label' Text='{Binding Content, RelativeSource={RelativeSource TemplatedParent}}'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='label' Property='TextDecorations' Value='Underline'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Navigation entry. Arrow keys move between entries, like a list. -->
  <Style x:Key='Nav' TargetType='RadioButton'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='MinHeight' Value='36'/>
    <Setter Property='Margin' Value='0,1'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='RadioButton'>
          <Grid Background='Transparent'>
            <Border x:Name='bg' CornerRadius='4' Background='{DynamicResource Hover}' Opacity='0'/>
            <Border x:Name='bar' Width='3' Height='16' CornerRadius='1.5' HorizontalAlignment='Left' Background='{DynamicResource Accent}' Opacity='0'/>
            <ContentPresenter Margin='12,0' VerticalAlignment='Center' RecognizesAccessKey='False'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='bg' Property='Opacity' Value='1'/>
            </Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='bg' Property='Opacity' Value='1'/>
              <Setter TargetName='bar' Property='Opacity' Value='1'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- The switch. Its motion is driven from code so it only animates on a real change. -->
  <Style x:Key='Switch' TargetType='CheckBox'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRound}'/>
    <Setter Property='Width' Value='40'/>
    <Setter Property='Height' Value='20'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='CheckBox'>
          <Grid Background='Transparent'>
            <Border CornerRadius='10' BorderThickness='1' BorderBrush='{DynamicResource StrokeControl}'/>
            <Border x:Name='fill' CornerRadius='10' Background='{DynamicResource Accent}' Opacity='0'/>
            <Ellipse x:Name='knob' Width='12' Height='12' HorizontalAlignment='Left' Margin='4,0,0,0' Fill='{DynamicResource Text2}'/>
            <Ellipse x:Name='knobOn' Width='12' Height='12' HorizontalAlignment='Left' Margin='4,0,0,0' Fill='{DynamicResource OnAccent}' Opacity='0'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter Property='Opacity' Value='0.5'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Tick box with its label, for the review list. -->
  <Style x:Key='Check' TargetType='CheckBox'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='MinHeight' Value='32'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='CheckBox'>
          <Grid Background='Transparent'>
            <Border x:Name='hover' CornerRadius='4' Background='{DynamicResource Hover}' Opacity='0'/>
            <Grid Margin='8,5'>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width='Auto'/>
                <ColumnDefinition Width='*'/>
              </Grid.ColumnDefinitions>
              <Border Width='18' Height='18' CornerRadius='3' BorderThickness='1' BorderBrush='{DynamicResource StrokeControl}' VerticalAlignment='Center'/>
              <Border x:Name='on' Width='18' Height='18' CornerRadius='3' Background='{DynamicResource Accent}' VerticalAlignment='Center' Opacity='0'>
                <Path Data='M 4.5,9.5 L 7.5,12.5 L 13.5,5.5' Stroke='{DynamicResource OnAccent}' StrokeThickness='1.6' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
              </Border>
              <ContentPresenter Grid.Column='1' Margin='12,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='False'/>
            </Grid>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='hover' Property='Opacity' Value='1'/>
            </Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='on' Property='Opacity' Value='1'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Search field: a line that turns to the accent colour when you type in it. -->
  <Style x:Key='Search' TargetType='TextBox'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='CaretBrush' Value='{DynamicResource Text}'/>
    <Setter Property='SelectionBrush' Value='{DynamicResource Accent}'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='Height' Value='32'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <Grid>
            <Border CornerRadius='4' Background='{DynamicResource Layer}' BorderBrush='{DynamicResource Stroke}' BorderThickness='1'/>
            <Border x:Name='line' Height='1' VerticalAlignment='Bottom' Margin='3,0' Background='{DynamicResource StrokeControl}'/>
            <ScrollViewer x:Name='PART_ContentHost' Margin='32,0,8,0' VerticalAlignment='Center' Focusable='False' HorizontalScrollBarVisibility='Hidden' VerticalScrollBarVisibility='Hidden'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'>
              <Setter TargetName='line' Property='Height' Value='2'/>
              <Setter TargetName='line' Property='Background' Value='{DynamicResource Accent}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- A slim scrollbar that is always there when there is something to scroll. -->
  <Style TargetType='ScrollBar'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Width' Value='14'/>
    <Setter Property='MinWidth' Value='14'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Grid Background='Transparent'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.DecreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False' IsTabStop='False'/>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False' IsTabStop='False'/>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType='Thumb'>
                      <Border Margin='4,2' CornerRadius='3' Background='{DynamicResource StrokeControl}' Opacity='0.7'/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ToolTip'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='HasDropShadow' Value='True'/>
    <Setter Property='Placement' Value='Top'/>
    <Setter Property='VerticalOffset' Value='-4'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToolTip'>
          <Border Background='{DynamicResource Layer}' BorderBrush='{DynamicResource Stroke}' BorderThickness='1' CornerRadius='4' Padding='10,6' MaxWidth='320'>
            <ContentPresenter TextElement.Foreground='{DynamicResource Text}' TextElement.FontSize='12'/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

</ResourceDictionary>";

        /// <summary>The colour names the theme provides. Everything on screen is painted with one of these.</summary>
        public static readonly string[] ThemeKeys =
        {
            "Bg", "Rail", "Layer", "Layer2", "Hover", "Stroke", "StrokeControl", "Text", "Text2", "Text3",
            "Ok", "Warn", "Bad", "Scrim", "Accent", "OnAccent", "AccentSoft",
        };

        /// <summary>Icon outlines on a 16 by 16 grid, drawn as 1.25 px strokes.</summary>
        public static readonly Dictionary<string, string> Icons = new Dictionary<string, string>
        {
            { "home", "M 2.5,7.4 L 8,2.8 L 13.5,7.4 V 13 a 0.5,0.5 0 0 1 -0.5,0.5 h -3 v -3.6 H 6 v 3.6 H 3 a 0.5,0.5 0 0 1 -0.5,-0.5 Z" },
            { "folder", "M 2,4.5 A 1.5,1.5 0 0 1 3.5,3 h 2.6 l 1.4,1.5 h 5 A 1.5,1.5 0 0 1 14,6 v 5.5 a 1.5,1.5 0 0 1 -1.5,1.5 h -9 A 1.5,1.5 0 0 1 2,11.5 Z" },
            { "desktop", "M 2.5,3 h 11 v 8.5 h -11 Z M 2.5,9 h 11 M 6,13.5 h 4" },
            { "search", "M 7,11.5 a 4.5,4.5 0 1 0 0,-9 a 4.5,4.5 0 0 0 0,9 Z M 10.4,10.4 l 3.1,3.1" },
            { "quiet", "M 5,11 V 7 a 3,3 0 0 1 4.6,-2.5 M 11,7.6 V 11 l 1,1.5 H 6 M 6.9,13.4 a 1.2,1.2 0 0 0 2.2,0 M 2.5,2.5 l 11,11" },
            { "terminal", "M 2.5,3.5 h 11 v 9 h -11 Z M 5,6.5 l 2,1.75 L 5,10 M 8.5,10 H 11" },
            { "apps", "M 3,3 h 4 v 4 H 3 Z M 9,3 h 4 v 4 H 9 Z M 3,9 h 4 v 4 H 3 Z M 9,9 h 4 v 4 H 9 Z" },
            { "history", "M 3.3,8 a 4.7,4.7 0 1 0 1.4,-3.3 M 3,3 v 2.3 h 2.3 M 8,5.5 V 8 l 1.8,1.2" },
            { "chevronRight", "M 6,3.5 L 10.5,8 L 6,12.5" },
            { "chevronDown", "M 3.5,6 L 8,10.5 L 12.5,6" },
            { "shield", "M 8,2 L 3,4 v 3.5 c 0,3 2.1,5.3 5,6.5 c 2.9,-1.2 5,-3.5 5,-6.5 V 4 Z" },
            { "check", "M 3.5,8.5 l 3,3 l 6,-7" },
            { "close", "M 4,4 l 8,8 M 12,4 l -8,8" },
            { "warning", "M 8,2.5 L 14,13 H 2 Z M 8,6.5 v 3 M 8,11.2 v 0.3" },
            { "sun", "M 8,5 a 3,3 0 1 0 0.01,0 Z M 8,1.5 v 1.5 M 8,13 v 1.5 M 1.5,8 H 3 M 13,8 h 1.5 M 3.4,3.4 l 1,1 M 11.6,11.6 l 1,1 M 12.6,3.4 l -1,1 M 4.4,11.6 l -1,1" },
            { "power", "M 8,2 v 5.5 M 4.6,4.2 a 5,5 0 1 0 6.8,0" },
            { "palette", "M 8,2 a 6,6 0 1 0 0,12 c 1,0 1.4,-0.9 0.9,-1.7 c -0.5,-0.8 0,-1.8 1,-1.8 h 1.3 a 2.8,2.8 0 0 0 2.8,-2.8 c 0,-3.1 -2.7,-5.7 -6,-5.7 Z M 5,7.5 v 0.2 M 7.5,5 v 0.2 M 10.5,5.5 v 0.2" },
            { "info", "M 8,14 A 6,6 0 1 0 8,2 a 6,6 0 0 0 0,12 Z M 8,7.3 v 3.4 M 8,5.2 v 0.3" },
        };

        /// <summary>Which icon each section uses.</summary>
        public static readonly Dictionary<string, string> ModuleIcons = new Dictionary<string, string>
        {
            { "Explorer", "folder" }, { "Desktop", "desktop" }, { "Look", "palette" }, { "Search", "search" }, { "Startup", "power" },
            { "Quiet", "quiet" }, { "Developer", "terminal" }, { "Apps", "apps" },
        };
    }
}
